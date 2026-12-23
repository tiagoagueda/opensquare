using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>What a freight terminal costs a year, how loud it is, and what its hours and staff do to its trains (#1363).</summary>
    public class TerminalBudgetTests
    {
        // The usual pace: a day of the calendar in two minutes.
        const int MsPerTick = 24_000;

        static readonly long Friday = GameCalendar.ToMilliseconds(2026, 1, 9);

        static long At(int days, int hour) => Friday + days * GameCalendar.MsPerDay + hour * 60 * GameCalendar.MsPerMinute;

        [Test]
        public void ATrainWaitsUntilTheTerminalOpens()
        {
            OpeningHours usual = TerminalBudget.DefaultHours;
            Assert.That(TerminalBudget.SecondsUntilOpen(usual, At(0, 12), MsPerTick), Is.Zero);
            Assert.That(TerminalBudget.SecondsUntilOpen(usual, At(0, 3), MsPerTick), Is.EqualTo(10), "two hours at five seconds each");
            Assert.That(TerminalBudget.SecondsUntilOpen(usual, At(0, 21), MsPerTick), Is.EqualTo((3 + 48 + 5) * 5), "over the weekend");
            Assert.That(TerminalBudget.SecondsUntilOpen(default, At(1, 3), MsPerTick), Is.Zero, "no hours: always");
            Assert.That(TerminalBudget.SecondsUntilOpen(OpeningHours.Always, At(1, 3), MsPerTick), Is.Zero);
            var night = new OpeningHours(22 * 60, 6 * 60, OpeningHours.EveryDay);
            Assert.That(TerminalBudget.SecondsUntilOpen(night, At(1, 3), MsPerTick), Is.Zero);
            Assert.That(TerminalBudget.SecondsUntilOpen(night, At(1, 6), MsPerTick), Is.EqualTo(16 * 5));
        }

        [Test]
        public void HoursNotSetAreTheUsualOnes()
        {
            Assert.That(TerminalBudget.HoursOf(0, 0, 0), Is.EqualTo(TerminalBudget.DefaultHours));
            Assert.That(TerminalBudget.HoursOf(360, 1_200, OpeningHours.EveryDay), Is.EqualTo(new OpeningHours(360, 1_200, OpeningHours.EveryDay)));
            Assert.That(TerminalBudget.HoursOf(0, 1_440, OpeningHours.EveryDay), Is.EqualTo(OpeningHours.Always));
            Assert.That(TerminalBudget.HoursOf(300, 300, OpeningHours.EveryDay), Is.EqualTo(OpeningHours.Always), "closes the minute it opens: day and night");
            Assert.That(TerminalBudget.HoursOf(9_999, 5, 1), Is.EqualTo(TerminalBudget.DefaultHours));
        }

        [TestCase(120_000, 0)]
        [TestCase(120_000, 60_000)]
        [TestCase(0, 60_000)]
        [TestCase(0, 0)]
        public void OutsideItsHoursATrainStandsFirstAndIsWorkedAfter(long offKg, long onKg)
        {
            TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.ContainerPad, 2));
            TransitVehicleType train = RailFreight.TrainOf(14);
            TerminalCalls.Call(t, 0, train, StockClass.Box, offKg, offKg, train, StockClass.Box, onKg, out int open);
            FreightCall call = TerminalCalls.Call(t, 0, train, StockClass.Box, offKg, offKg, train, StockClass.Box, onKg, out int shut, 500);
            Assert.That(shut, Is.EqualTo(offKg + onKg > 0 ? open + 500 : 0), "nobody waits for nothing");
            if (offKg > 0) Assert.That(WagonLoads.AtCall(call, 0, 700), Is.EqualTo(1f), "still full while it waits");
            if (onKg > 0) Assert.That(WagonLoads.AtCall(call, 0, shut), Is.EqualTo(1f));
        }

        [Test]
        public void ShortOfStaffItWorksSlower()
        {
            TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.ContainerPad, 2));
            int jobs = TerminalBudget.JobsOf(t);
            Assert.That(jobs, Is.GreaterThan(4));
            long full = t.KgPerHour(StockClass.Box, true, 14);
            t.Staffing = TerminalBudget.Staffing(jobs / 2, jobs);
            Assert.That(t.KgPerHour(StockClass.Box, true, 14), Is.EqualTo(full / 2).Within(full / 10));
            t.Staffing = TerminalBudget.Staffing(0, jobs);
            Assert.That(t.KgPerHour(StockClass.Box, true, 14), Is.EqualTo(full / 4), "a quarter at least");
            Assert.That(TerminalBudget.Staffing(jobs + 3, jobs), Is.EqualTo(1f));
            Assert.That(TerminalBudget.Staffing(0, 0), Is.EqualTo(1f));
            t.Hours = OpeningHours.Always;
            Assert.That(TerminalBudget.JobsOf(t), Is.GreaterThan(jobs), "more hours, more people");
        }

        [Test]
        public void EachTerminalHasAnIdOfItsOwnForItsStaff()
        {
            Assert.That(TerminalBudget.PostId(5), Is.EqualTo(TerminalBudget.PostIdBase + 5));
            Assert.That(TerminalBudget.PostId((1ul << 25) + 5), Is.EqualTo(TerminalBudget.PostIdBase + 5), "persistent ids run on past them");
            Assert.That(TerminalBudget.PostId(ulong.MaxValue), Is.LessThan(1 << 28));
        }

        [Test]
        public void UpkeepFollowsWhatAPartIsWorth()
        {
            FreightPartCosts costs = FreightPartCosts.Default();
            long price = costs.PlaceCents(LoadingPlaceKind.ContainerPad, 100f, 20f, 1), upkeep = costs.PlaceUpkeepCents(LoadingPlaceKind.ContainerPad, 100f, 20f, 1);
            Assert.That(TerminalBudget.PlaceUpkeepCents(LoadingPlaceKind.ContainerPad, 100f, 20f, 1, price, costs), Is.EqualTo(upkeep));
            Assert.That(TerminalBudget.PlaceUpkeepCents(LoadingPlaceKind.ContainerPad, 100f, 20f, 1, 2 * price, costs), Is.EqualTo(2 * upkeep).Within(1));
            Assert.That(TerminalBudget.PlaceUpkeepCents(LoadingPlaceKind.ContainerPad, 100f, 20f, 1, 0, costs), Is.Zero);
            long silo = costs.StorageCents(FreightStorageKind.Silo, 0f, 500, TankProduct.None);
            Assert.That(TerminalBudget.StorageUpkeepCents(FreightStorageKind.Silo, 0f, 500, TankProduct.None, silo, costs), Is.EqualTo(costs.StorageUpkeepCents(FreightStorageKind.Silo, 0f, 500, TankProduct.None)));
            Assert.That(TerminalBudget.GateUpkeepCents(costs.GateCents(2), costs), Is.GreaterThan(0));

            TerminalModel t = Terminal(1, default, 410f);
            Assert.That(TerminalBudget.SortingUpkeepCents(t, costs), Is.Zero, "its track is kept with the railways");
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Hump, Length = 100f });
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Bowl, Length = 400f });
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Bowl, Length = 400f });
            Assert.That(TerminalBudget.SortingUpkeepCents(t, costs), Is.EqualTo(costs.RoleUpkeepCents(FreightTrackRole.Hump) + 2 * costs.RoleUpkeepCents(FreightTrackRole.Bowl)));
        }

        [Test]
        public void NoiseIsThatOfItsPlacesAndItsSorting()
        {
            FreightPartCosts costs = FreightPartCosts.Default();
            TerminalModel t = Terminal(1, default, 410f, Place(LoadingPlaceKind.ContainerPad));
            Assert.That(TerminalBudget.NoiseDb(t, costs), Is.EqualTo(costs.NoiseOf(LoadingPlaceKind.ContainerPad, 1)).Within(1e-3f));
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Arrival, Length = 400f });
            float flat = TerminalBudget.NoiseDb(t, costs);
            Assert.That(flat, Is.EqualTo(FreightPartCosts.AddNoise(new List<float> { costs.NoiseOf(LoadingPlaceKind.ContainerPad, 1), costs.Part(FreightPartKeys.FlatYard).AverageNoiseDb })).Within(1e-3f));
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Hump, Length = 100f });
            Assert.That(TerminalBudget.NoiseDb(t, costs), Is.GreaterThan(flat + 5f), "a hump's brakes squeal");
            Assert.That(TerminalBudget.NoiseDb(new TerminalModel(), costs), Is.Zero);
        }
    }
}
