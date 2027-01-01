using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>What the game's own carrier tells a haulier a trip takes (#1694, #1949): its own routes, the bays and their queues, in real seconds that are the same at every pace.</summary>
    public class HaulierTimesTests
    {
        const int Day = 24, Month = 720;
        const int Second = SimConstants.TicksPerSecond;
        static readonly MapPoint Depot = new MapPoint(125, -2), Seller = new MapPoint(1_125, -2), Buyer = new MapPoint(3_125, 998);

        TrafficNetwork m_Network;
        TrafficSim m_Sim;
        ulong m_Tick;

        [SetUp]
        public void SetUp()
        {
            EconomySession.Reset(); // no economy: each firm has one yard bay
            BusyHour.Clear();
            m_Network = GridNetwork.Build(new GridNetwork.Options { Columns = 15, Rows = 6, BlockSize = 250f });
        }

        TrafficFreightCarrier Carrier(int pace)
        {
            m_Tick = 0;
            TrafficSim sim = m_Sim = new TrafficSim(m_Network);
            return new TrafficFreightCarrier(() => sim, () => m_Tick) { Calendar = () => (m_Tick, (long)m_Tick * pace * 1_000 / Second, pace * 1_000 / Second) };
        }

        static Shipment Job(long kg, long id = 1) =>
            new Shipment { Id = id, FromFirm = 1, ToFirm = 2, LinkId = -1, MassKg = kg, From = Seller, To = Buyer, Mode = TransportMode.Road };

        static DeliveryLoad Load(DeliveryVehicle v, long kg) => new DeliveryLoad { Vehicle = v, MassKg = kg };

        [Test]
        public void TheDriveIsItsOwnRoutesAtEveryPace([Values(DeliveryVehicle.Van, DeliveryVehicle.RigidLorry, DeliveryVehicle.ArticulatedLorry)] DeliveryVehicle v)
        {
            int day = Carrier(Day).DriveSeconds(Seller, Buyer, v);
            Assert.That(day, Is.InRange(3_000 / 13.9 - 1, 3_000 / 7.0), "three kilometres of streets");
            Assert.That(Carrier(Month).DriveSeconds(Seller, Buyer, v), Is.EqualTo(day));
            Assert.That(Carrier(Day).DriveSeconds(Seller, new MapPoint(3_125, 9_000), v), Is.EqualTo(-1), "no road there");
            Assert.That(new TrafficFreightCarrier(() => null, () => 0).DriveSeconds(Seller, Buyer, v), Is.EqualTo(-1), "no roads at all");
        }

        [Test]
        public void AJamTakesItLonger()
        {
            m_Network = GridNetwork.Build(new GridNetwork.Options { FourWayControl = IntersectionControl.Signal });
            TrafficFreightCarrier carrier = Carrier(Day);
            MapPoint west = new MapPoint(3, 50), east = new MapPoint(197, 150);
            int free = carrier.DriveSeconds(west, east, DeliveryVehicle.RigidLorry);
            for (int i = 0; i < 240; i++)
            {
                int from = i % 3;
                m_Sim.AddTrip(TravelMode.Car, GridNetwork.DrivingLane(m_Network, from, from + 3), 5f, GridNetwork.DrivingLane(m_Network, 3 + (i + 1) % 3, 6 + (i + 1) % 3), 80f, (ulong)(i * Second));
            }

            for (int i = 0; i < 240 * Second; i++) m_Sim.Step(++m_Tick);
            Assert.That(carrier.DriveSeconds(west, east, DeliveryVehicle.RigidLorry), Is.GreaterThan(free));
        }

        [Test]
        public void TheQueueAtABayIsTheSameSecondsAtEveryPace([Values(Day, Month)] int pace)
        {
            TrafficFreightCarrier carrier = Carrier(pace);
            DeliveryLoad load = Load(DeliveryVehicle.RigidLorry, 6_000);
            double alone = Deliveries.HandlingSeconds(load, CargoClass.General, BayKind.Yard);
            Assert.That(carrier.BaySeconds(Job(6_000), load, false, 0), Is.EqualTo(alone).Within(1));
            for (int i = 1; i <= 3; i++) carrier.Dispatch(Job(6_000, i));
            Assert.That(carrier.BaySeconds(Job(6_000), load, false, 0), Is.EqualTo(4 * alone).Within(1 + pace / Day), "three are before it");
            Assert.That(carrier.BaySeconds(Job(6_000), load, false, 600), Is.EqualTo(4 * alone - 600).Within(1 + pace / Day), "ten minutes of it are over when it is there");
            Assert.That(carrier.BaySeconds(Job(6_000), load, false, 100_000), Is.EqualTo(alone).Within(1));
            Assert.That(carrier.BaySeconds(Job(6_000), load, true, 0), Is.EqualTo(alone).Within(1), "the buyer's is free");
            Assert.That(carrier.Stats.Handled.Sum(), Is.EqualTo(3), "asking books nothing");
        }

        [Test]
        public void AtTheMapEdgeOnlyItsOwnLoadingCounts([Values(Day, Month)] int pace)
        {
            TrafficFreightCarrier carrier = Carrier(pace);
            DeliveryLoad load = Load(DeliveryVehicle.ArticulatedLorry, 20_000);
            Shipment In(long id) => new Shipment { Id = id, FromFirm = -1, ToFirm = 2, LinkId = 3, MassKg = 20_000, From = Seller, To = Buyer, Mode = TransportMode.Road };
            Shipment Out(long id) => new Shipment { Id = id, FromFirm = 1, ToFirm = -1, LinkId = 3, MassKg = 20_000, From = Seller, To = Buyer, Mode = TransportMode.Road };
            double own = Deliveries.HandlingSeconds(load, CargoClass.General, BayKind.Dock);
            for (int i = 1; i <= 5 * TrafficFreightCarrier.LinkDocks; i++) carrier.Dispatch(In(i));
            Assert.That(carrier.Stats.BayWaitSeconds, Is.GreaterThan(0), "the docks there are full");
            Assert.That(carrier.BaySeconds(In(1_000), load, false, 0), Is.EqualTo(own).Within(1), "loading there");
            Assert.That(carrier.BaySeconds(Out(1_001), load, true, 0), Is.EqualTo(own).Within(1), "and unloading");
        }

        /// <summary>A haulier's job on empty streets between two yards: out 1 km, 3 km loaded, and back. The minutes it is away by the straight line and a fixed half hour, and by the roads and bays.</summary>
        [Test]
        public void WhatAJobTakesOnEmptyStreets()
        {
            var said = new List<string>();
            foreach (DeliveryLoad load in new[] { Load(DeliveryVehicle.Van, 1_000), Load(DeliveryVehicle.RigidLorry, 6_000), Load(DeliveryVehicle.ArticulatedLorry, 20_000) })
            {
                TrafficFreightCarrier carrier = Carrier(Day);
                int speed = DirectFreight.SpeedMps[(int)TransportMode.Road];
                double before = (Depot.DistanceTo(Seller) + Seller.DistanceTo(Buyer) + Buyer.DistanceTo(Depot)) * 1.3 / speed + DirectFreight.LoadingMs / 1_000;
                Shipment s = Job(load.MassKg);
                int now = carrier.DriveSeconds(Depot, Seller, load.Vehicle) + carrier.BaySeconds(s, load, false, 0) + carrier.DriveSeconds(Seller, Buyer, load.Vehicle)
                    + carrier.BaySeconds(s, load, true, 0) + carrier.DriveSeconds(Buyer, Depot, load.Vehicle);
                said.Add($"{load.Vehicle} {before / 60:0} {now / 60.0:0}");
            }

            Assert.That(string.Join(", ", said), Is.EqualTo("Van 43 23, RigidLorry 43 54, ArticulatedLorry 43 132"), "the drives are as before; the bays are what differs");
        }
    }
}
