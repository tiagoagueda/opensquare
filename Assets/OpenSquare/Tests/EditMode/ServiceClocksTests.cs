using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using PortBudget = OpenSquare.Core.Transport.PortBudget;
using SimConstants = OpenSquare.Core.SimConstants;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Vehicles, planes and ships move on the movement clock; wages, upkeep and trips are the calendar's. What each service
    /// earns and costs in a calendar month is the same at every pace the game has (issue #1782).
    /// </summary>
    public class ServiceClocksTests
    {
        const ulong Second = SimConstants.TicksPerSecond;

        /// <summary>Real things a drawn one stands for at a day, a week, a month (the default) and a quarter an hour.</summary>
        static readonly int[] Paces = { 24, 168, 720, 2_160 };

        [SetUp, TearDown]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirFreight.Current = null;
        }

        static MunicipalBudget Budget() => new MunicipalBudget(new FixedFiscalRules(), GameCalendar.DefaultStartMs);

        static long Income(MunicipalBudget budget, string line) => budget.Current.Income.TryGetValue(line, out long cents) ? cents : 0;

        [Test]
        public void ThePacesStandForWhatTheCalendarRunsFaster()
        {
            for (int i = 0; i < Paces.Length; i++)
            {
                Assert.That(TransitSampling.Factor((long)Math.Round(Paces[i] * TransitSampling.MovementMsPerTick), 1), Is.EqualTo(Paces[i]));
            }

            Assert.That(TransitSampling.Real(7, 720), Is.EqualTo(5_040));
            Assert.That(TransitSampling.Real(7, 0), Is.EqualTo(7), "nobody set a pace: one stands for one");
        }

        // ------------------------------------------------------------ lines beyond the map

        /// <summary>A straight double-track railway from x = -300 to +300.</summary>
        static TrafficNetwork Railway()
        {
            var input = new NetworkInput();
            float3[] at = { new float3(-300, 0, 0), float3.zero, new float3(300, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            string preset = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
            for (int i = 0; i < 2; i++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = RoadPresets.Get(preset) });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>One round of a train to a town beyond the map: its tickets are for as many trains as its kilometres, and as many as the line wizard promised.</summary>
        [Test]
        public void ATrainBeyondTheMapEarnsWhatTheWizardSaysAtEveryPace([ValueSource(nameof(Paces))] int scale)
        {
            var hour = new Timetable();
            hour.SetAllDays(new[] { new ServicePeriod(12 * 60, 13 * 60, 120) });
            var sim = new TrafficSim(Railway());
            var line = new BusLineInput
            {
                Number = 1, Shape = LineShape.TwoWay, Timetable = hour, VehicleType = "commuter.emu4",
                Depot = (2, new float2(-150, 6)), Buses = 1, Powered = true, Outside = (CoachLinks.EdgeKey(1), new float2(295, 6)), OutsideKm = OutsideLinks.MinDistanceKm(TransitMode.CommuterRail),
            };
            line.Stops.Add((2, new float2(-150, 6)));
            var trains = new BusService { TimeScale = scale };
            trains.Rebuild(sim, new[] { line }, 0);
            BusService.Line running = trains.Lines[0];
            LineDayStats booked = trains.Book.Line(1);

            ulong tick = 0;
            long fares = 0;
            for (int i = 0; i < 60 * 60 * SimConstants.TicksPerSecond && booked.VehicleKm < 2 * running.OutsideKm * scale; i++)
            {
                fares = booked.FaresCents; // before those of the next round get on
                sim.Step(++tick);
                trains.Update(tick, GameCalendar.ToMilliseconds(2027, 4, 14, 12));
            }

            Assert.That(booked.VehicleKm, Is.EqualTo(running.RoundGeometry.RoundKm * scale).Within(0.01 * scale), "a whole round");

            FleetEstimate e = FleetEstimate.For(running.Type, running.RoundGeometry, hour);
            int days = 0;
            foreach (int d in FleetEstimate.DaysPerYear) days += d;
            double riders = e.YearlyOutsideRiders / (double)(days * e.WeekdayDepartures);
            Assert.That(riders, Is.GreaterThan(100));
            double promised = FareChecks.Collected((long)Math.Round(riders * e.OutsideFareCents), trains.EvasionBpOf(1));
            Assert.That(fares / (double)scale, Is.EqualTo(promised).Within(1.0));
            Assert.That(trains.Stats.OutsideOut, Is.EqualTo((long)Math.Round(riders / 2) * scale), "and those carried are counted as real people");
        }
    }
}
