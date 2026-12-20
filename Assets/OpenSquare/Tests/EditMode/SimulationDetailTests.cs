using NUnit.Framework;
using OpenSquare.Core.Calendar;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The simulation detail's rules (#816), Unity-free: how it multiplies
    /// the pace's trip sampling and the city sizes it states.
    /// </summary>
    public class SimulationDetailTests
    {
        [Test]
        public void FullDetailIsThePaceAlone()
        {
            foreach (CalendarPace pace in new[] { CalendarPace.DayPerHour, CalendarPace.WeekPerHour, CalendarPace.MonthPerHour, CalendarPace.QuarterPerHour })
            {
                Assert.That(TripSampling.SampleEvery(pace, SimulationDetail.Full), Is.EqualTo(TripSampling.SampleEvery(pace)), pace.ToString());
            }
        }

        [Test]
        public void EachStepHalvesTheTripsOnTheStreets()
        {
            Assert.That(TripSampling.SampleEvery(CalendarPace.DayPerHour, SimulationDetail.Reduced), Is.EqualTo(2));
            Assert.That(TripSampling.SampleEvery(CalendarPace.DayPerHour, SimulationDetail.Light), Is.EqualTo(4));
            Assert.That(TripSampling.SampleEvery(CalendarPace.MonthPerHour, SimulationDetail.Light), Is.EqualTo(120));
            Assert.That(SimulationDetails.TripFactor((SimulationDetail)9), Is.EqualTo(1), "an unknown value samples as Full");
        }

        [Test]
        public void FullIsTheDefaultAndOnlyTheThreeAreKnown()
        {
            Assert.That(default(SimulationDetail), Is.EqualTo(SimulationDetail.Full), "older saves and new games");
            Assert.That(SimulationDetails.All, Is.EqualTo(new[] { SimulationDetail.Full, SimulationDetail.Reduced, SimulationDetail.Light }));
            foreach (SimulationDetail d in SimulationDetails.All) Assert.That(SimulationDetails.IsValid(d), Is.True);
            Assert.That(SimulationDetails.IsValid((SimulationDetail)3), Is.False);
            Assert.That(SimulationDetails.IsValid((SimulationDetail)255), Is.False);
        }

        [Test]
        public void EachSettingStatesTheCityItSuits()
        {
            Assert.That(SimulationDetails.ResidentsUpTo(SimulationDetail.Full), Is.EqualTo(125_000));
            Assert.That(SimulationDetails.ResidentsUpTo(SimulationDetail.Reduced), Is.EqualTo(250_000));
            Assert.That(SimulationDetails.ResidentsUpTo(SimulationDetail.Light), Is.EqualTo(500_000));
            Assert.That(SimulationDetails.Explain(SimulationDetail.Full), Does.Contain("125"));
            Assert.That(SimulationDetails.Explain(SimulationDetail.Light), Does.Contain("One in 4").And.Contain("500"));
            Assert.That(SimulationDetails.English(SimulationDetail.Reduced), Is.EqualTo("Reduced"));
        }
    }
}
