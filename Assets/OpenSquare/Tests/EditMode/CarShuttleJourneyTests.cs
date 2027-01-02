using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The journeys with a car shuttle that take no place of their own (#1581): they are among the many real vehicles a
    /// place aboard stands for, so they cross in the time quoted without a booking. Without traffic, so every drive is an estimate.
    /// </summary>
    public class CarShuttleJourneyTests
    {
        const int Tps = SimConstants.TicksPerSecond;

        static (CarShuttles shuttles, ShuttleLine line) Line()
        {
            var s = new CarShuttles();
            var car = ShuttleVehicle.Car;
            var lorry = ShuttleVehicle.Lorry;
            ShuttleLine line = s.Keep(7, new ShuttleTrain(new[] { new[] { car, car, car }, new[] { lorry } }), 0f, 0f, 2000f, 0f, 120f, 120f, 600, 0);
            return (s, line);
        }

        [Test]
        public void ATripWithoutAPlaceCrossesInTheTimeQuotedWithoutABooking()
        {
            (CarShuttles s, ShuttleLine line) = Line();
            var journeys = new CarShuttleJourneys();
            var trip = new TripRequest { TripId = 11, PersonId = 5, Weight = 30 };
            float crossing = s.Quote(line, 0, ShuttleVehicle.Car, 1, 10 * Tps, Tps).Seconds;
            journeys.StartTrip(s, trip, 7, 0, new float2(-100f, 0f), float2.zero, new float2(2100f, 0f), false, false, 10f, 0, places: 0);
            Assert.That(line.Ends[0].Waiting, Is.Empty, "nothing queues for it");
            Assert.That(journeys.Journeys.Count, Is.EqualTo(1));

            var done = new List<TripOutcome>();
            ulong across = 10 * Tps + (ulong)math.round((double)crossing * Tps);
            journeys.Step(s, across - 1, (l, e) => null);
            journeys.TakeOutcomes(done);
            Assert.That(done, Is.Empty, "still on its way");
            journeys.Step(s, across, (l, e) => null);
            journeys.TakeOutcomes(done);
            Assert.That(done.Count, Is.EqualTo(1));
            Assert.That(done[0].Arrived, Is.EqualTo(1));
            Assert.That(done[0].Weight, Is.EqualTo(30), "it still stands for its trips");
            Assert.That(done[0].TravelSeconds, Is.EqualTo((int)(across / Tps)));
            Assert.That(journeys.Journeys, Is.Empty);
        }

        [Test]
        public void OneWithPlacesIsBookedAndLeftAloneUntilItsTrainArrives()
        {
            (CarShuttles s, ShuttleLine line) = Line();
            var journeys = new CarShuttleJourneys();
            journeys.StartTrip(s, new TripRequest { TripId = 1, Weight = 30 }, 7, 0, float2.zero, float2.zero, float2.zero, false, false, 0f, 0, places: 2);
            Assert.That(line.Ends[0].Vehicles, Is.EqualTo(2), "its places, not its weight");
            journeys.StartTrip(s, new TripRequest { TripId = 2, Weight = 3 }, 7, 0, float2.zero, float2.zero, float2.zero, false, false, 0f, 0);
            Assert.That(line.Ends[0].Vehicles, Is.EqualTo(5), "without a word on places, one a car");
            journeys.Step(s, 1_000_000, (l, e) => null);
            Assert.That(journeys.Journeys.Count, Is.EqualTo(2), "no train came");
        }

        [Test]
        public void AClosedShuttleLeavesATripWithoutAPlaceBehind()
        {
            (CarShuttles s, ShuttleLine _) = Line();
            var journeys = new CarShuttleJourneys();
            journeys.StartTrip(s, new TripRequest { TripId = 3, Weight = 1 }, 7, 0, float2.zero, float2.zero, float2.zero, false, false, 0f, 0, places: 0);
            s.Close(7);
            journeys.Step(s, 1_000_000, (l, e) => null);
            var done = new List<TripOutcome>();
            journeys.TakeOutcomes(done);
            Assert.That(done.Count, Is.EqualTo(1));
            Assert.That(done[0].Arrived, Is.Zero);
        }

        [Test]
        public void EveryRealVehicleThatTakesAShuttleIsCounted()
        {
            // Issue #1414: a trip's weight and each lorry, whatever places they take.
            (CarShuttles s, ShuttleLine _) = Line();
            var journeys = new CarShuttleJourneys { Records = new ShuttleRecords() };
            journeys.StartTrip(s, new TripRequest { TripId = 1, Weight = 30 }, 7, 0, float2.zero, float2.zero, float2.zero, false, false, 0f, 0, places: 0);
            var lorry = new LorryForTrain
            {
                Shipment = new Shipment { Id = 99, FromFirm = 1, ToFirm = 2, LinkId = -1, To = new MapPoint(2000, 0), Mode = TransportMode.Road },
                Load = new DeliveryLoad { Vehicle = DeliveryVehicle.ArticulatedLorry, MassKg = 20_000 }, Most = 30,
            };
            TrainForLorry first = journeys.TakeLorry(s, lorry, new ShuttleQuote { Ok = true, Line = 7 }, float2.zero, 0);
            Assert.That(first.Taken, Is.True);
            long place = 0;
            foreach (ShuttleJourney j in journeys.Journeys.Values) place = j.Rider == ShuttleRider.Lorry ? j.Ticket : place;
            Assert.That(journeys.TakeLorry(s, lorry, new ShuttleQuote { Ok = true, Line = 7, Ticket = place }, float2.zero, 0).Taken, Is.True);
            Assert.That(journeys.CountOf(ShuttleRider.Lorry), Is.EqualTo(1), "the second shares the first one's place (#1694)");
            ShuttleMonth year = journeys.Records.Year();
            Assert.That((year.Cars, year.Coaches, year.Lorries), Is.EqualTo((30L, 0L, 2L)));
        }

        [Test]
        public void TheThroughTrafficChecksInOrIsTurnedAwayAndTellsWhich()
        {
            // Issue #1414: from beyond the map, with no road to drive, it is at the terminal at once.
            (CarShuttles s, ShuttleLine line) = Line();
            var journeys = new CarShuttleJourneys();
            var gate = new List<(int line, ShuttleVehicle kind, bool booked)>();
            journeys.StartCrossing(s, ShuttleVehicle.Lorry, 7, 0, null, float2.zero, false, null, 0);
            journeys.TakeCrossings(gate);
            Assert.That(gate, Is.EqualTo(new[] { (7, ShuttleVehicle.Lorry, true) }));
            Assert.That(line.Ends[0].Vehicles, Is.EqualTo(1));
            Assert.That(journeys.CountOf(ShuttleRider.Crossing), Is.EqualTo(1));

            gate.Clear();
            s.SetEnds(line, (6, 2_500, 2), (6, 5, 2), -1, 0);
            journeys.StartCrossing(s, ShuttleVehicle.Car, 7, 1, null, float2.zero, false, null, 0);
            journeys.TakeCrossings(gate);
            Assert.That(gate, Is.EqualTo(new[] { (7, ShuttleVehicle.Car, false) }), "no lane is long enough there");
            Assert.That(journeys.CountOf(ShuttleRider.Crossing), Is.EqualTo(1), "it is gone");
            var done = new List<TripOutcome>();
            journeys.TakeOutcomes(done);
            Assert.That(done, Is.Empty, "it is nobody's trip");
        }

        [Test]
        public void TheThroughTrafficsCountsSurviveASaveAndAnOlderSaveHasNone()
        {
            using var world = new World("Crossing world");
            CarShuttleSystem before = world.GetOrCreateSystemManaged<CarShuttleSystem>();
            before.Crossings.CheckedIn(ShuttleVehicle.Car, 720);
            before.Records.Carry(ShuttleVehicle.Car, 720);
            var sections = new List<SaveSection> { new CrossingSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> saved = WorldSaver.Capture(world.EntityManager, sections, warnings);
            foreach ((List<SaveChunk> chunks, long cars) in new[] { (saved, 720L), (new List<SaveChunk>(), 0L) })
            {
                using var loaded = new World("Loaded crossing world");
                CarShuttleSystem system = loaded.GetOrCreateSystemManaged<CarShuttleSystem>();
                system.Crossings.FerryStopped = true;
                system.Records.Carry(ShuttleVehicle.Lorry, 5);
                WorldSaver.Restore(loaded.EntityManager, chunks, sections, warnings);
                Assert.That(system.Crossings.ThisMonth.Shuttle(ShuttleVehicle.Car), Is.EqualTo(cars));
                Assert.That(system.Crossings.FerryStopped, Is.False);
                Assert.That((system.Records.Year().Cars, system.Records.Year().Lorries), Is.EqualTo((cars, 0L)));
            }
        }
    }
}
