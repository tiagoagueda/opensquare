using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What an airport of parts tells its flights of freighters (decision T13),
    /// and the express firm of its sort hub (decision AK2), issue #1421
    /// (docs/AVIATION.md "Air cargo").
    /// </summary>
    public class AirportIntegratorTests
    {
        [SetUp, TearDown]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirFreight.Current = null;
        }

        static readonly AircraftType Freighter = new AircraftType { Key = 3, FullId = "test/freighter", CargoTonnes = 100, Wingspan = 60.3, Length = 63.8 };
        static readonly AircraftType Jet = new AircraftType { Key = 1, FullId = "test/jet", Seats = 180, Wingspan = 35.8, Length = 37.6 };

        static AirportPart PassengerStand(Airport a, float x, CodeLetter letter = CodeLetter.C)
        {
            AirportPart p = a.Plan.Add(new AirportPart { Kind = AirportPartKind.Stand, Stand = StandKind.Remote, Letter = letter, HeadingDeg = 180f, Points = { (x, -520f) } });
            a.Invalidate();
            return p;
        }

        /// <summary>An airport with fire cover for large planes; in a book at day 10.</summary>
        static (AirportBook book, Airport a) Airport()
        {
            Airport a = AirportCargoTests.Field();
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.FireStation, Value = 10, Points = { (300f, 150f) } });
            var book = new AirportBook();
            book.Add(a);
            book.Advance(10);
            return (book, a);
        }

        static AirportPart Hub(Airport a, int size = 1)
        {
            AirportPart hub = AirportCargoTests.Building(a, 300f, AirportPartKind.SortHub, size, 216f, 108f);
            AirportCargoTests.Docks(a, hub, 40);
            return hub;
        }

        static void NightKit(Airport a)
        {
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.Tower, Points = { (-300f, -500f) } });
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.Windsock, Value = 1, Points = { (-300f, -150f) } });
            a.Invalidate();
        }

        static AirportCurfew Curfew(CurfewScheme scheme, bool exempt)
        {
            var rules = new NoiseRules();
            if (exempt) rules.Apply("night_waves_exempt", "true");
            return new AirportCurfew(scheme, 0, rules);
        }

        [Test]
        public void WhatKeepsAnExpressFirmOutIsNamedOneByOne()
        {
            (AirportBook book, Airport a) = Airport();
            const IntegratorNeed All = IntegratorNeed.Hub | IntegratorNeed.FreighterStand | IntegratorNeed.NightControl;
            Assert.That(AirportIntegrator.MissingFor(a, true), Is.EqualTo(All));
            AirportPart hub = Hub(a);
            book.Touch(a);
            Assert.That(AirportIntegrator.MissingFor(a, true), Is.EqualTo(IntegratorNeed.FreighterStand | IntegratorNeed.NightControl));
            Assert.That(Warnings(a, hub).Count(w => w.StartsWith("No parcel company")), Is.EqualTo(2), "the checks say them too");
            AirportCargoTests.FreighterStand(a, 100f);
            NightKit(a);
            book.Touch(a);
            Assert.That(AirportIntegrator.MissingFor(a, true), Is.EqualTo(IntegratorNeed.None));
            Assert.That(AirportIntegrator.MissingFor(a, false), Is.EqualTo(IntegratorNeed.NightFlights));
            Assert.That((AirportIntegrator.Suits(a, true), AirportIntegrator.Suits(a, false)), Is.EqualTo((true, false)));
            Assert.That(Warnings(a, hub).Any(w => w.StartsWith("No parcel company")), Is.False);
        }

        static string[] Warnings(Airport a, AirportPart part)
        {
            var found = new System.Collections.Generic.List<AirportFinding>();
            AirportCargo.Check(new AirportLayout(a.Type, a.Runway, a.Plan), found);
            return found.Where(f => f.PartId == part.Id && f.Level == FindingLevel.Warn).Select(f => f.English).ToArray();
        }

        // ---------------------------------------------------------------- the stands (T13)

        [Test]
        public void FreightersUsePassengerStandsUntilTheFirstFreighterStandAndNeverAgain()
        {
            (AirportBook book, Airport a) = Airport();
            AirportPart passengers = PassengerStand(a, 450f, CodeLetter.E);
            book.Touch(a);
            Airfield f = a.ToAirfield();
            Assert.That(f.Stands.Single().Use, Is.EqualTo(StandUse.Any));
            Assert.That(f.Takes(Freighter), Is.True);
            Assert.That(f.FreighterMovementsPerHour, Is.EqualTo(0));
            Assert.That(f.FreighterTurnSeconds, Is.Null, "without cargo parts its turn is what it was");
            Assert.That(GroundMovements.TurnOf(a, passengers, Freighter.Design, null, new FlightCargo()).Minutes, Is.EqualTo(GroundMovements.TurnOf(a, passengers, Freighter.Design).Minutes));

            // One still being built changes nothing; the day it opens it does.
            AirportPart own = AirportCargoTests.FreighterStand(a, 100f);
            own.OpensDay = 20;
            book.Touch(a);
            Assert.That(a.ToAirfield().Stands.Single().Use, Is.EqualTo(StandUse.Any));
            book.Advance(20);
            f = a.ToAirfield();
            Assert.That(f.Stands.Single(s => s.Id == own.Id).Use, Is.EqualTo(StandUse.Freighters));
            Assert.That(f.Stands.Single(s => s.Id == passengers.Id).Use, Is.EqualTo(StandUse.Passengers));
            Assert.That(f.Takes(Freighter) && f.Takes(Jet), Is.True);
            Assert.That(f.FreighterMovementsPerHour, Is.EqualTo(12 / 16.0).Within(1e-9), "six turns a day over the airside's sixteen hours");
            Assert.That(f.FreighterKgPerDay, Is.EqualTo(1_200_000));

            // Removed: no freighter comes until there is one again, also after a load.
            a.Plan.Remove(own.Id);
            book.Touch(a);
            f = a.ToAirfield();
            Assert.That(f.Stands.Single().Use, Is.EqualTo(StandUse.Passengers));
            Assert.That(f.Takes(Freighter), Is.False);
            Assert.That(f.Takes(Jet), Is.True);
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) a.Plan.Write(w);
            stream.Position = 0;
            using (var r = new BinaryReader(stream)) a.Plan = AirportPlan.Read(r);
            a.Invalidate();
            Assert.That(a.ToAirfield().Stands.Single().Use, Is.EqualTo(StandUse.Passengers));
        }

        [Test]
        public void AFreighterMustFitAFreighterStandNotThePassengers()
        {
            (AirportBook book, Airport a) = Airport();
            PassengerStand(a, 450f);   // code C
            book.Touch(a);
            Assert.That(a.ToAirfield().Takes(Freighter), Is.False, "a code E freighter fits no code C stand");
            AirportPart own = AirportCargoTests.FreighterStand(a, 100f, letter: CodeLetter.C);
            book.Touch(a);
            Assert.That(a.ToAirfield().Takes(Freighter), Is.False);
            own.Letter = CodeLetter.E;
            book.Touch(a);
            Airfield f = a.ToAirfield();
            Assert.That(f.Takes(Freighter), Is.True);
            Assert.That(f.Takes(new AircraftType { Key = 9, Seats = 365, Wingspan = 60.3, Length = 63.8 }), Is.False, "its size brings no larger passenger planes");
        }

        [Test]
        public void ACargoOnlyAirportFliesByItsFreighterStands()
        {
            (AirportBook book, Airport a) = Airport();
            AirportCargoTests.FreighterStand(a, 100f);
            AirportCargoTests.FreighterStand(a, 300f);
            book.Touch(a);
            Airfield f = a.ToAirfield();
            Assert.That(f.PassengerMovementsPerHour, Is.EqualTo(0));
            Assert.That(f.MovementsPerHourOrDefault, Is.EqualTo(24 / 16.0).Within(1e-9));
        }

        [Test]
        public void AFreightersTurnAtItsStandIsByItsGoods()
        {
            (AirportBook book, Airport a) = Airport();
            AirportPart own = AirportCargoTests.FreighterStand(a, 100f);
            AirportCargoTests.Docks(a, AirportCargoTests.Building(a, 300f), 24);
            book.Touch(a);
            var full = new FlightCargo { Stage = CargoStage.Outbound, UnloadedKg = 100_000 };
            full.Load[AirTreatment.General] = 100_000;
            Airfield f = a.ToAirfield();
            double alone = f.FreighterTurnSeconds(Freighter, own.Id, 0, 0, full), empty = f.FreighterTurnSeconds(Freighter, own.Id, 0, 0, new FlightCargo { Stage = CargoStage.Outbound });
            // The shed's 90 m pass 18 containers of 2.5 t an hour, 45 t: 133 minutes each way, slower than the loaders.
            Assert.That(AirportCargo.AirsideTonnesPerHour(a.Plan, 10), Is.EqualTo(45).Within(1e-9));
            Assert.That(alone / 60, Is.EqualTo(6 + 2 * 100 / 45.0 * 60).Within(0.01));
            Assert.That(empty, Is.LessThan(0.6 * alone), "with nothing to move only its fuel keeps it, by lorry from outside");
            Assert.That(f.FreighterTurnSeconds(Freighter, own.Id, 1, 1, full), Is.GreaterThan(1.9 * alone - 1_000), "a second one shares the shed's front");
            Turnaround.Plan drawn = GroundMovements.TurnOf(a, own, Freighter.Design, null, full);
            Assert.That(drawn.Minutes * 60, Is.EqualTo(alone).Within(0.01), "the vehicles are drawn for the same turn");
        }

        [Test]
        public void AFreighterStandNeedsNoBusesMealsOrCleaners()
        {
            (AirportBook _, Airport a) = Airport();
            AirportPart own = AirportCargoTests.FreighterStand(a, 100f, kind: StandKind.Contact);
            int[] fleet = GroundVehicles.Fleet(new[] { own }, 100, false);
            foreach (GroundPool none in new[] { GroundPool.Bus, GroundPool.Catering, GroundPool.Cleaning, GroundPool.BeltLoader, GroundPool.Ambulift }) Assert.That(fleet[(int)none], Is.EqualTo(0), none.ToString());
            Assert.That((fleet[(int)GroundPool.Tug], fleet[(int)GroundPool.HoldLoader], fleet[(int)GroundPool.BaggageTrain], fleet[(int)GroundPool.Stairs]), Is.EqualTo((1, 2, 2, 1)));

            var visits = GroundMovements.Visits(null, own, Freighter.Design, Turnaround.Work(Freighter.Design, new Turnaround.Setting { Stand = StandKind.Remote, NoseIn = true }));
            Assert.That(visits.Any(v => v.Type == GroundVehicles.ApronBus || v.Type == GroundVehicles.Catering || v.Type == GroundVehicles.CleaningVan || v.Type == GroundVehicles.Pca), Is.False);
            Assert.That(visits.Count(v => v.Type == GroundVehicles.Stairs), Is.EqualTo(1), "the crew's");
            Assert.That(visits.Any(v => v.Type == GroundVehicles.MainDeckLoader), Is.True);
        }

        // ---------------------------------------------------------------- the integrator (AK2)

        [Test]
        public void ItMovesInOnceThereIsAHubAFreighterStandAndTheRightToWorkAtNight()
        {
            (AirportBook book, Airport a) = Airport();
            Assert.That(book.StepIntegrators(null), Is.False);
            AirportPart hub = Hub(a);
            book.Touch(a);
            Assert.That(book.StepIntegrators(null), Is.False, "no freighter stand");
            AirportCargoTests.FreighterStand(a, 100f, -500f);
            book.Touch(a);
            Assert.That(book.StepIntegrators(null), Is.False, "nobody and no lights at night");
            NightKit(a);
            book.Touch(a);
            Assert.That(book.StepIntegrators(Curfew(CurfewScheme.NightBan, false)), Is.False, "a curfew bans the wave");
            Assert.That(AirportCargo.IdlePosts(a), Is.EqualTo(600), "nobody works in the empty hub");
            Assert.That(AirCargoCharges.RentCentsPerYear(a), Is.EqualTo(0));

            uint revision = book.Revision;
            Assert.That(book.StepIntegrators(Curfew(CurfewScheme.NightBan, true)), Is.True, "where the rules exempt night waves it comes all the same");
            Assert.That(book.Revision, Is.GreaterThan(revision), "the flights look again");
            AirIntegrator firm = a.Plan.Cargo.Integrator;
            Assert.That((firm.Firm, firm.SinceDay, firm.LacksSinceDay), Is.EqualTo((a.Number, 10L, long.MinValue)));
            Assert.That(AirportCargo.LacksOf(a.Plan, hub, 10), Is.EqualTo(CargoLack.None));
            Assert.That(AirportCargo.IdlePosts(a), Is.EqualTo(0), "its own staff");
            Assert.That(AirCargoCharges.RentCentsPerYear(a), Is.EqualTo(23_328 * 60 * 100L), "and its rent");
            Assert.That(book.StepIntegrators(Curfew(CurfewScheme.NightBan, true)), Is.False, "nothing more to do");
        }

        [Test]
        public void ItLeavesAfterNinetyDaysWithoutOneOfTheThree()
        {
            (AirportBook book, Airport a) = Airport();
            Hub(a);
            AirportCargoTests.FreighterStand(a, 100f, -500f);
            NightKit(a);
            book.Touch(a);
            Assert.That(book.StepIntegrators(null), Is.True);
            AirportCurfew ban = Curfew(CurfewScheme.LongBan, false);
            void To(long day, AirportCurfew curfew)
            {
                book.Advance(day);
                book.StepIntegrators(curfew);
            }

            To(30, ban);
            Assert.That(a.Plan.Cargo.Integrator.LacksSinceDay, Is.EqualTo(30));
            Assert.That(a.ToAirfield().NightWavePerHour, Is.EqualTo(0), "no wave meanwhile");
            To(119, ban);
            Assert.That(a.Plan.Cargo.Integrator.IsIn, Is.True, "89 days");
            To(119, null);
            Assert.That(a.Plan.Cargo.Integrator.LacksSinceDay, Is.EqualTo(long.MinValue), "all there again: the days start over");
            To(130, ban);
            To(219, ban);
            Assert.That(a.Plan.Cargo.Integrator.IsIn, Is.True);

            // A save in between keeps the days.
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) a.Plan.Write(w);
            stream.Position = 0;
            using (var r = new BinaryReader(stream)) a.Plan = AirportPlan.Read(r);
            book.Touch(a);
            To(220, ban);
            Assert.That(a.Plan.Cargo.Integrator.IsIn, Is.False, "90 days");
            Assert.That(AirportCargo.IdlePosts(a), Is.EqualTo(600));
            To(221, null);
            Assert.That(a.Plan.Cargo.Integrator.SinceDay, Is.EqualTo(221), "and a new one comes when all is there");
        }

        [Test]
        public void ItsNightWaveCarriesTheNightsShareOfItsSort()
        {
            (AirportBook book, Airport a) = Airport();
            Hub(a);
            for (int i = 0; i < 4; i++) AirportCargoTests.FreighterStand(a, 60f + 100f * i, -500f);
            NightKit(a);
            book.Touch(a);
            Airfield before = a.ToAirfield();
            Assert.That(before.NightWavePerHour, Is.EqualTo(0));
            book.StepIntegrators(null);
            // 60 000 parcels an hour for five hours at 4 kg are 1 200 t a day: half at night, half of that in, 100 t a plane.
            Assert.That(AirportIntegrator.WaveLandings(a), Is.EqualTo(3));
            Airfield f = a.ToAirfield();
            Assert.That(f.NightWavePerHour, Is.EqualTo(6 / 5.0).Within(1e-9), "three landings and three take-offs from 23:00 to 04:00");
            Assert.That(before.FreighterMovementsPerHour - f.FreighterMovementsPerHour, Is.EqualTo(6 / 16.0).Within(1e-9), "they are part of what the stands turn round in a day");
            Assert.That(Enumerable.Range(0, 24).Where(AirportIntegrator.InWave), Is.EqualTo(new[] { 0, 1, 2, 3, 23 }));
        }
    }
}
