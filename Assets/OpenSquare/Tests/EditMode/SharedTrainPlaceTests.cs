using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lorries that share a place on a rolling road or a car shuttle where the calendar runs faster than the trains (#1694): who
    /// may join whom, that each load is delivered once whatever happens, and the save. At a day an hour each has its own place.
    /// </summary>
    public class SharedTrainPlaceTests
    {
        const int Rolling = RailFreight.LineNumberBase + 3, Tunnel = 7, Second = SimConstants.TicksPerSecond, Headway = 3_600, Month = 30;
        static readonly MapPoint Firm = new MapPoint(3, 50), Gate = new MapPoint(197, 150), Away = new MapPoint(9_000, 0);
        static readonly GoodDef Cloth = new GoodDef { Id = "cloth", Cargo = CargoClass.General }, Fuel = new GoodDef { Id = "fuel", Cargo = CargoClass.Liquid };

        CarShuttles m_Shuttles;
        CarShuttleJourneys m_Journeys;
        ulong m_Now;

        [SetUp]
        public void SetUp()
        {
            m_Now = 100;
            m_Shuttles = new CarShuttles();
            m_Journeys = new CarShuttleJourneys { GoodOf = _ => Cloth };
            Keep(Rolling, 1);
            Keep(Tunnel, -1);
        }

        /// <summary>A line of trains of two lorries, with lanes for three, whose far end is beyond the map or not.</summary>
        ShuttleLine Keep(int number, int beyond)
        {
            var train = new ShuttleTrain(new List<ShuttleVehicle[]> { new[] { ShuttleVehicle.Lorry }, new[] { ShuttleVehicle.Lorry } });
            ShuttleLine line = m_Shuttles.Keep(number, train, Gate.X, Gate.Z, Away.X, Away.Z, 600f, 600f, Headway, m_Now);
            m_Shuttles.SetEnds(line, (1, 60, 1), (1, 60, 1), beyond, m_Now);
            return line;
        }

        static LorryForTrain Lorry(long id, bool import, int firm = 3, GoodDef good = null, int most = Month, DeliveryVehicle vehicle = DeliveryVehicle.ArticulatedLorry, long kg = 20_000) => new LorryForTrain
        {
            Shipment = new Shipment { Id = id, FromFirm = import ? -1 : firm, ToFirm = import ? firm : -1, LinkId = 5, From = import ? Away : Firm, To = import ? Firm : Away, Mode = TransportMode.Road },
            Load = new DeliveryLoad { Vehicle = vehicle, MassKg = kg }, Good = good ?? Cloth, HandlingSeconds = 10f, RoadSeconds = most > 1 ? 1_000f : 0f, Most = most,
        };

        /// <summary>As the system asks: first for a place to share, then for one of its own.</summary>
        TrainForLorry Send(LorryForTrain lorry, int number = Rolling, float there = 60f)
        {
            ShuttleLine line = m_Shuttles.Find(number);
            bool import = lorry.Shipment.FromFirm < 0 && number == Rolling;
            int from = import ? 1 : 0;
            if (import) there = 0f;
            ShuttleQuote q = m_Journeys.PlaceToShare(m_Shuttles, lorry, m_Now)?.Invoke(line, from, there) ?? default;
            if (!q.Ok) q = m_Shuttles.Quote(line, from, ShuttleVehicle.Lorry, 1, m_Now + (ulong)(there * Second), Second);
            if (!q.Ok) return default;
            q.DriveThereSeconds = there;
            var gate = new float2(Gate.X, Gate.Z);
            return number == Rolling ? m_Journeys.TakeRollingRoad(m_Shuttles, lorry, q, gate, import, m_Now) : m_Journeys.TakeLorry(m_Shuttles, lorry, q, gate, m_Now);
        }

        int[] Sharing => m_Journeys.Journeys.Values.Select(j => j.Loads.Count).ToArray();

        List<ShuttleFreightArrival> Step()
        {
            m_Journeys.Step(m_Shuttles, m_Now, (_, end) => end == 0 ? new float2(Gate.X, Gate.Z) : new float2(Away.X, Away.Z));
            var off = new List<ShuttleFreightArrival>();
            m_Journeys.TakeFreight(off);
            return off;
        }

        static IEnumerable<long> Ids(int from, int count) => Enumerable.Range(from, count).Select(i => (long)i);

        // ------------------------------------------------------------ who joins whom

        [Test]
        public void AtADayAnHourEachLorryHasItsOwnPlace([Values] bool import)
        {
            Assert.That(m_Journeys.PlaceToShare(m_Shuttles, Lorry(1, import, most: 1), m_Now), Is.Null);
            for (int i = 1; i <= 3; i++)
            {
                TrainForLorry t = Send(Lorry(i, import, most: 1));
                Assert.That((t.Taken, t.Undrawn), Is.EqualTo((true, false)));
            }

            Assert.That(Sharing, Is.EqualTo(new[] { 1, 1, 1 }));
            Assert.That(m_Journeys.Journeys.Values.Select(j => j.HandlingSeconds), Is.All.EqualTo(10f));
        }

        [Test]
        public void APlaceTakesAsManyLorriesAsThereAreDaysInAnHour([Values] bool import)
        {
            for (int i = 1; i <= 31; i++) Assert.That(Send(Lorry(i, import, kg: 1_000 + i)).Taken, Is.True);
            Assert.That(Sharing, Is.EqualTo(new[] { 30, 1 }));
            ShuttleJourney first = m_Journeys.Journeys.Values.First();
            Assert.That(first.Loads.Select(g => (g.Shipment, g.Kg)), Is.EqualTo(Ids(1, 30).Select(i => (i, 1_000L + i))), "each with its own kilograms");
            Assert.That(first.HandlingSeconds, Is.EqualTo(300f).Within(0.01f), "at the bay one after the other");
            Assert.That(m_Shuttles.Find(Rolling).Ends[import ? 1 : 0].Vehicles, Is.EqualTo(2), "two drawn");
        }

        [Test]
        public void OnlyTheSameGoodAndKindOfLorryFromTheSameSenderToTheSameReceiverShares()
        {
            Send(Lorry(1, true));
            Send(Lorry(2, true, firm: 4));
            Send(Lorry(3, true, good: Fuel));
            Assert.That(Sharing, Is.EqualTo(new[] { 1, 1, 1 }));
            SetUp();
            Send(Lorry(1, true));
            Send(Lorry(2, true, vehicle: DeliveryVehicle.RigidLorry));
            Send(Lorry(3, false));
            Assert.That(Sharing, Is.EqualTo(new[] { 1, 1, 1 }));
        }

        [Test]
        public void OnACarShuttleBothEndsAreTheSame()
        {
            LorryForTrain Across(long id, int seller, int buyer)
            {
                LorryForTrain l = Lorry(id, false);
                (l.Shipment.FromFirm, l.Shipment.ToFirm) = (seller, buyer);
                return l;
            }

            Send(Across(1, 3, 8), Tunnel);
            Send(Across(2, 3, 9), Tunnel);
            Send(Across(3, 4, 8), Tunnel);
            Send(Across(4, 3, 8), Tunnel);
            Assert.That(Sharing, Is.EqualTo(new[] { 2, 1, 1 }));
        }

        [Test]
        public void FullLanesDoNotStopOneThatShares()
        {
            for (int i = 1; i <= 3; i++) Assert.That(Send(Lorry(i, false, firm: i)).Taken, Is.True);
            Assert.That(Send(Lorry(4, false, firm: 4)).Taken, Is.False, "no lane for a fourth");
            Assert.That(Send(Lorry(5, false, firm: 2)).Taken, Is.True);
            Assert.That(Sharing, Is.EqualTo(new[] { 1, 2, 1 }));
        }

        [Test]
        public void OneWhoseDriveIsLongerThanTheWaitHasItsOwnPlace()
        {
            Send(Lorry(1, false));
            Send(Lorry(2, false), there: Headway);
            Assert.That(Sharing, Is.EqualTo(new[] { 1, 1 }), "the train goes in half an hour or so");
            Send(Lorry(3, false), there: 600f);
            Assert.That(Sharing, Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void OnlyThoseAheadOfTheSharedPlaceAreAhead()
        {
            ShuttleLine line = m_Shuttles.Find(Rolling);
            for (int i = 1; i <= 3; i++) Send(Lorry(i, false, firm: i));
            long first = m_Journeys.Journeys.Keys.First(), last = m_Journeys.Journeys.Keys.Last();
            ShuttleQuote a = m_Shuttles.QuoteWith(line, 0, ShuttleVehicle.Lorry, first, true, 0f, m_Now, Second), b = m_Shuttles.QuoteWith(line, 0, ShuttleVehicle.Lorry, last, true, 0f, m_Now, Second);
            Assert.That((a.Ok, a.Ticket, a.WaitSeconds), Is.EqualTo((true, first, Headway * 0.5f)));
            Assert.That((b.Ok, b.Ticket, b.WaitSeconds), Is.EqualTo((true, last, Headway * 1.5f)), "behind a whole train");
            Assert.That(m_Shuttles.QuoteWith(line, 0, ShuttleVehicle.Lorry, 999, true, 0f, m_Now, Second).Ok, Is.False);
        }

        // ------------------------------------------------------------ delivered once

        [Test]
        public void EachLoadIsDeliveredOnceAndNobodyJoinsOneAboard()
        {
            ShuttleLine line = m_Shuttles.Find(Rolling);
            for (int i = 1; i <= 5; i++) Send(Lorry(i, true));
            m_Now += 600 * Second;
            Assert.That(m_Shuttles.CarryBeyond(line, 0, m_Now), Is.EqualTo(1), "one drawn lorry");
            Send(Lorry(6, true));
            Assert.That(Sharing, Is.EqualTo(new[] { 5, 1 }), "the next one waits for another train");
            m_Now += 600 * Second;
            Assert.That(m_Shuttles.Work(line, 0, 0, m_Now, Second), Is.EqualTo(1));
            List<ShuttleFreightArrival> off = Step();
            Assert.That(off.Select(a => a.Shipment), Is.EqualTo(Ids(1, 5)));
            Assert.That(off.Select(a => a.Tick), Is.All.EqualTo(m_Now + 50 * Second), "unloaded together");
            Assert.That(Step(), Is.Empty);
        }

        [Test]
        public void OnesLeftBehindComeByRoadAndOnceEach([Values] bool several)
        {
            for (int i = 1; i <= 3; i++) Send(Lorry(i, true, most: several ? Month : 1));
            m_Shuttles.Close(Rolling);
            List<ShuttleFreightArrival> off = Step();
            Assert.That(off.Select(a => a.Shipment), Is.EqualTo(Ids(1, 3)));
            ulong lost = 100; // the line was seen last then
            Assert.That(off.Select(a => a.Tick), Is.All.EqualTo(lost + (ulong)(several ? 1_030 : 10) * Second), "at a day an hour at once, as ever");
            Assert.That(m_Journeys.Journeys, Is.Empty);
        }

        // ------------------------------------------------------------ on the streets

        [Test]
        public void TheLorryDrawnStandsForThoseItHasWhenItSetsOff()
        {
            var sim = new TrafficSim(GridNetwork.Build(new GridNetwork.Options()));
            m_Journeys.Follow(sim, m_Now);
            Assert.That(Send(Lorry(1, false)).Undrawn, Is.False);
            Assert.That(Send(Lorry(2, false)).Undrawn, Is.True, "the first had set off");
            Assert.That(sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 1 }));
            Assert.That(m_Journeys.Journeys.Values.Single().Leg, Is.EqualTo(ShuttleLeg.ToTerminal));

            // Coming in, they wait beyond the map and drive from the terminal together: none is counted before.
            ShuttleLine line = m_Shuttles.Find(Rolling);
            for (int i = 3; i <= 6; i++) Assert.That(Send(Lorry(i, true)).Undrawn, Is.False);
            m_Now += 600 * Second;
            m_Shuttles.CarryBeyond(line, 0, m_Now);
            m_Shuttles.Work(line, 0, 0, m_Now + 1, Second);
            Assert.That(Step(), Is.Empty);
            Assert.That(sim.Agents.Select(a => a.StandsFor), Is.EqualTo(new[] { 1, 4 }));
            Assert.That(m_Journeys.LorryOf(1).Loads.Count, Is.EqualTo(4));
            Assert.That(m_Journeys.LorryOf(2), Is.Null);
            Assert.That(m_Journeys.LorryOf(-1), Is.Null, "those waiting have no agent");
        }

        // ------------------------------------------------------------ on the cards

        [Test]
        public void TheCardsTellOneLorrysLoadAndThatOfAllThatShareItsPlace()
        {
            Send(Lorry(1, false, good: Fuel, kg: 21_000));
            Send(Lorry(2, false, good: Fuel, kg: 19_000));
            Send(Lorry(3, false, good: Fuel, kg: 5_000));
            ShuttleJourney j = m_Journeys.Journeys.Values.Single();
            Assert.That(j.OwnKg, Is.EqualTo(21_000L), "a placard says what one lorry has");
            Assert.That(j.LoadKg, Is.EqualTo(45_000L));
            (int lorries, long kg) = m_Journeys.Real(j.Ticket, 1);
            Assert.That(lorries, Is.EqualTo(3));
            Assert.That(kg, Is.EqualTo(45_000L));
            (lorries, kg) = m_Journeys.Real(j.Ticket + 1, 2);
            Assert.That(lorries, Is.EqualTo(2), "nobody knows that ticket");
            Assert.That(kg, Is.EqualTo(0L));
        }

        [Test]
        public void TheCarrierCountsThemAndTellsTheDays([Values(24, 720)] int pace)
        {
            var asked = new List<LorryForTrain>();
            var carrier = new TrafficFreightCarrier(() => null, () => m_Now) { Calendar = () => (m_Now, 0L, pace * 1_000 / Second) };
            carrier.RollingRoad = (lorry, _) =>
            {
                asked.Add(lorry);
                return new TrainForLorry { Taken = true, Seconds = 1_800f * asked.Count, Undrawn = asked.Count > 1 };
            };
            carrier.Dispatch(new Shipment { Id = 1, Good = -1, FromFirm = -1, ToFirm = 3, LinkId = 5, From = Away, To = Firm, MassKg = 50_000, Mode = TransportMode.Road });
            Assert.That(asked.Select(l => l.Load.MassKg).Sum(), Is.EqualTo(50_000L));
            Assert.That(asked.Count, Is.EqualTo(2));
            Assert.That(asked.Select(l => l.Most), Is.All.EqualTo(pace / 24));
            Assert.That(asked.All(l => l.RoadSeconds > 0f), Is.EqualTo(pace > 24));
            Assert.That(carrier.Sampling.Undrawn(DeliveryVehicle.ArticulatedLorry), Is.EqualTo(1L));
            Assert.That(carrier.DaysOnTheWay(1), Is.EqualTo(pace > 24 ? 30 : 0), "the last of them, an hour");
        }

        // ------------------------------------------------------------ saves

        CarShuttleJourneys Read(byte[] bytes, int version)
        {
            using var ms = new MemoryStream(bytes);
            var back = new CarShuttleJourneys { GoodOf = _ => Cloth };
            back.Read(new SaveReader(default, ms, version, new Dictionary<ulong, Entity>(), new List<string>()));
            Assert.That(ms.Position, Is.EqualTo(bytes.Length), "all of it read");
            return back;
        }

        [Test]
        public void ALoadedGameKnowsWhoMayJoinAndAnOlderSavesLorriesKeepTheirPlace()
        {
            Send(Lorry(1, false));
            Send(Lorry(2, false));
            byte[] saved;
            using (var ms = new MemoryStream())
            {
                m_Journeys.Write(new SaveWriter(default, ms, new List<string>()));
                saved = ms.ToArray();
            }

            m_Journeys = Read(saved, new CarShuttleSaveSection().Version);
            ShuttleJourney j = m_Journeys.Journeys.Values.Single();
            Assert.That((j.FromFirm, j.ToFirm, j.RoadSeconds), Is.EqualTo((3, -1, 1_000f)));
            Assert.That(j.Loads.Select(g => (g.Shipment, g.Kg)), Is.EqualTo(new[] { (1L, 20_000L), (2L, 20_000L) }));
            Send(Lorry(3, false));
            Assert.That(Sharing, Is.EqualTo(new[] { 3 }), "sold beyond the map: only the save knows whose it is");

            // Version 3: the same without the firms, where it set off and the seconds by road.
            m_Journeys = Read(saved.Take(saved.Length - 20).ToArray(), 3);
            j = m_Journeys.Journeys.Values.Single();
            Assert.That((j.FromFirm, j.ToFirm, j.RoadSeconds), Is.EqualTo((ShuttleJourney.NotKnown, ShuttleJourney.NotKnown, 0f)));
            Send(Lorry(3, false));
            Assert.That(Sharing, Is.EqualTo(new[] { 2, 1 }));
        }

        [Test]
        public void ADamagedSaveIsRefused()
        {
            Send(Lorry(1, false));
            using var ms = new MemoryStream();
            m_Journeys.Write(new SaveWriter(default, ms, new List<string>()));
            byte[] bytes = ms.ToArray();
            BitConverter.GetBytes(float.NaN).CopyTo(bytes, bytes.Length - 4);
            Assert.Throws<InvalidDataException>(() => Read(bytes, 4));
        }
    }
}
