using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>How many real vehicles one drawn stands for (#1783, #1949): the busy hour's share, and the number each keeps over road edits and saves.</summary>
    public class BusyHourTests
    {
        [TearDown]
        public void TearDown()
        {
            BusyHour.Clear();
            MotorcycleRules.Clear();
        }

        [Test]
        public void WithAllDrivingAVehicleStandsForAsManyAsACarTripDoes()
        {
            foreach (CalendarPace pace in new[] { CalendarPace.DayPerHour, CalendarPace.WeekPerHour, CalendarPace.MonthPerHour, CalendarPace.QuarterPerHour })
            {
                foreach (SimulationDetail detail in new[] { SimulationDetail.Full, SimulationDetail.Reduced, SimulationDetail.Light })
                {
                    Assert.That(BusyHour.RealPerDrawn(TripSampling.SampleEvery(pace), BusyHour.All, detail), Is.EqualTo(TripSampling.SampleEvery(pace, detail)), $"{pace}, {detail}");
                }
            }
        }

        [Test]
        public void WithABusyHoursShareItStandsForTheOthersToo()
        {
            Assert.That(BusyHour.RealPerDrawn(1, 100), Is.EqualTo(10));
            Assert.That(BusyHour.RealPerDrawn(7, 100), Is.EqualTo(70));
            Assert.That(BusyHour.RealPerDrawn(30, 100), Is.EqualTo(300));
            Assert.That(BusyHour.RealPerDrawn(90, 100), Is.EqualTo(900));
            Assert.That(BusyHour.RealPerDrawn(30, 100, SimulationDetail.Light), Is.EqualTo(1200));
            Assert.That(BusyHour.RealPerDrawn(1, 80), Is.EqualTo(13), "12.5: the nearest");
            Assert.That(BusyHour.RealPerDrawn(1, 900), Is.EqualTo(1), "1.1");
            Assert.That(BusyHour.RealPerDrawn(0, 5000), Is.EqualTo(1), "never less than itself");
            Assert.That(BusyHour.RealPerDrawn(1, 0), Is.EqualTo(100), "nor for more than the smallest share gives");
        }

        [Test]
        public void TheSharesGoByCountryAndAreAllWithoutRules()
        {
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(1000));
            Assert.That(BusyHour.LorriesPermille, Is.EqualTo(1000));
            var cars = new CountryRule<int>(100);
            cars.Add("JP", 80);
            BusyHour.Set(cars, new CountryRule<int>(120));
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(100));
            MotorcycleRules.Set(0, null, "JP");
            Assert.That(BusyHour.CarsPermille, Is.EqualTo(80));
            Assert.That(BusyHour.LorriesPermille, Is.EqualTo(120));
        }

        static TrafficNetwork Grid() => GridNetwork.Build(new GridNetwork.Options());

        /// <summary>A lorry for 30, a car for itself, one for 300 that sets off later, and one for 0, which is itself.</summary>
        static TrafficSim Traffic(out int[] agents)
        {
            TrafficNetwork network = Grid();
            var sim = new TrafficSim(network);
            int start = GridNetwork.DrivingLane(network, 1, 4), end = GridNetwork.DrivingLane(network, 4, 7);
            agents = new[]
            {
                sim.AddTrip(TravelMode.Car, start, 5f, end, 80f, 0, AgentProfile.Truck, standsFor: 30),
                sim.AddTrip(TravelMode.Car, start, 5f, end, 80f, 60),
                sim.AddTrip(TravelMode.Car, start, 5f, end, 80f, 100_000, standsFor: 300),
                sim.AddTrip(TravelMode.Car, start, 5f, end, 80f, 100_000, standsFor: 0),
            };
            for (ulong t = 1; t <= 5 * SimConstants.TicksPerSecond; t++) sim.Step(t);
            return sim;
        }

        static void Expect(TrafficSim sim, int[] agents, params int[] standFor)
        {
            for (int i = 0; i < agents.Length; i++) Assert.That(sim.Agents[agents[i]].StandsFor, Is.EqualTo(standFor[i]), $"agent {i}");
        }

        static byte[] Bytes(TrafficSim s, int layout = TrafficSim.StateVersion)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true)) s.WriteState(w, layout);
            return stream.ToArray();
        }

        static TrafficSim Read(byte[] bytes, TrafficNetwork network, int version = TrafficSim.StateVersion)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            TrafficSim sim = TrafficSim.ReadState(r, network, version);
            Assert.That(r.BaseStream.Position, Is.EqualTo(r.BaseStream.Length), "read to the end");
            return sim;
        }

        [Test]
        public void AVehicleStandsForAsManyAfterARoadEdit()
        {
            TrafficSim sim = Traffic(out int[] agents);
            Expect(sim, agents, 30, 1, 300, 1);
            Expect(TrafficSim.Rebuild(sim, Grid()), agents, 30, 1, 300, 1);
        }

        [Test]
        public void AVehicleStandsForAsManyInASavedGame()
        {
            TrafficSim sim = Traffic(out int[] agents);
            byte[] saved = Bytes(sim);
            TrafficSim back = Read(saved, sim.Network);
            Assert.That(back.LoadedExactly, Is.True);
            Expect(back, agents, 30, 1, 300, 1);
            Assert.That(Bytes(back), Is.EqualTo(saved), "read back, it writes the same bytes");

            // Onto other roads: a street more, so the agents are put back by the road's key.
            TrafficSim moved = Read(saved, GridNetwork.Build(new GridNetwork.Options { Columns = 4 }));
            Assert.That(moved.LoadedExactly, Is.False);
            Expect(moved, agents, 30, 1, 300, 1);
        }

        [Test]
        public void InAnOlderSaveEachStandsForItself()
        {
            TrafficSim sim = Traffic(out int[] agents);
            byte[] old = Bytes(sim, 15);
            Assert.That(old.Length, Is.LessThan(Bytes(sim).Length));
            Expect(Read(old, sim.Network, 15), agents, 1, 1, 1, 1);
        }

        [Test]
        public void WhatItStandsForChangesNothingOfItsDrive()
        {
            TrafficNetwork network = Grid();
            var ends = new List<ulong>();
            foreach (int standsFor in new[] { 1, 300 })
            {
                var sim = new TrafficSim(network);
                int id = sim.AddTrip(TravelMode.Car, GridNetwork.DrivingLane(network, 1, 4), 5f, GridNetwork.DrivingLane(network, 4, 7), 80f, 0, AgentProfile.Truck, standsFor: standsFor);
                for (ulong t = 1; t <= 300 * SimConstants.TicksPerSecond && !sim.Agents[id].Finished; t++) sim.Step(t);
                Assert.That(sim.Agents[id].Arrived, Is.True);
                ends.Add(sim.Agents[id].FinishTick);
            }

            Assert.That(ends[1], Is.EqualTo(ends[0]));
        }
    }
}
