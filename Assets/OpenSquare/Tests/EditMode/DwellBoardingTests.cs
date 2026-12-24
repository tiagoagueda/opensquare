using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The dwell model of #1368 and #1393: door channels from door width and no doubling, getting off and getting on
    /// one after the other (overlapping only through a door of two channels or more), the busiest door, a flat penalty
    /// for the steps up to a platform, screen doors, and a planned dwell from the busiest hour's loads. Free of Unity.
    /// </summary>
    public class DwellBoardingTests
    {
        const float Tolerance = 1e-3f;

        /// <summary>A vehicle with <paramref name="doors"/> doorways a side of <paramref name="widthMm"/>, built as the game builds one from a file.</summary>
        static TransitVehicleType Make(TransitMode mode, int doors, int widthMm, bool rail, int floorMm = 0, bool stepFree = true, double boardingS = 2.0, int seats = 30, int standing = 60)
        {
            var spec = new VehicleSpec
            {
                Seats = seats, Standing = standing, Doors = doors, DoorWidthMm = widthMm, FloorMm = floorMm, BoardingSeconds = boardingS, StepFree = stepFree,
            };
            return TransitVehicleCatalog.FromSpec("t", "t", mode, "city-bus", spec);
        }

        [Test]
        public void ChannelsComeFromDoorWidthAndAreNotDoubled()
        {
            Assert.That(Make(TransitMode.Bus, 2, 900, false).DoorChannels, Is.EqualTo(2), "two single doors: one channel each");
            Assert.That(Make(TransitMode.Bus, 2, 1300, false).DoorChannels, Is.EqualTo(4), "two double doors: two channels each");
            Assert.That(Make(TransitMode.HighSpeedRail, 1, 900, true).DoorChannels, Is.EqualTo(1), "a single-leaf door is one stream");
            Assert.That(Make(TransitMode.Bus, 3, 0, false).DoorChannels, Is.EqualTo(3), "no width: a channel a door");
        }

        [Test]
        public void ATrainAddsItsCarsChannels()
        {
            TransitVehicleType car = Make(TransitMode.Metro, 3, 1300, true);
            TransitVehicleType two = TransitVehicleCatalog.Coupled(car, 2, "x2", "x2");
            Assert.That(two.DoorChannels, Is.EqualTo(2 * car.DoorChannels));
            Assert.That(two.Doors, Is.EqualTo(2 * car.Doors));
        }

        [Test]
        public void GettingOffAndGettingOnFollowOneAnotherThroughOneChannel()
        {
            // One single door: 6 s of door, then 10 people off at 1.2 s (0.6 x 2) and 5 on at 2 s, one after the other.
            TransitVehicleType bus = Make(TransitMode.Bus, 1, 900, false);
            Assert.That(bus.DoorSeconds, Is.EqualTo(10f));
            float expected = 10f + 10 * bus.AlightSeconds + 5 * bus.BoardSeconds;
            Assert.That(DwellModel.Seconds(bus, 10, 5, 0), Is.EqualTo(expected).Within(Tolerance), "not the longer of the two (#1368)");
        }

        [Test]
        public void ADoorOfTwoChannelsOverlapsOnlyALittle()
        {
            // A rail car with one 1,300 mm door, every door boarding: two channels, a quarter of the shorter stream at once.
            TransitVehicleType car = Make(TransitMode.Metro, 1, 1300, true);
            float off = 8 * car.AlightSeconds;
            float on = 6 * car.BoardSeconds;
            float expected = car.DoorSeconds + (off + on - DwellModel.Overlap * System.Math.Min(off, on)) / 2f;
            Assert.That(DwellModel.Seconds(car, 8, 6, 0), Is.EqualTo(expected).Within(Tolerance));
        }

        [Test]
        public void TheBusiestDoorSetsTheDwell()
        {
            // Three doors, tickets checked off the vehicle: each takes a third, the busiest a fifth more.
            TransitVehicleType bus = Make(TransitMode.Bus, 3, 900, false);
            var stop = new StopBoarding(false, true);
            float getOn = bus.BoardSeconds * DwellModel.OffBoardFareFactor + DwellModel.StepBoardSeconds * 0;
            float expected = bus.DoorSeconds + 30 * getOn * bus.PeakDoorShare / 3f;
            Assert.That(DwellModel.Seconds(bus, 0, 30, 0, stop), Is.EqualTo(expected).Within(Tolerance));
            Assert.That(bus.PeakDoorShare, Is.EqualTo(1.2f));
        }

        [Test]
        public void WithFaresAtTheDriverEveryoneBoardsAtTheFrontDoor()
        {
            TransitVehicleType bus = Make(TransitMode.Bus, 2, 900, false);
            float front = 20 * bus.BoardSeconds;
            Assert.That(DwellModel.Seconds(bus, 0, 20, 0), Is.EqualTo(bus.DoorSeconds + front).Within(Tolerance), "one queue at the driver");
            Assert.That(DwellModel.Seconds(bus, 0, 20, 0, new StopBoarding(false, true)), Is.LessThan(bus.DoorSeconds + front * 0.7f), "off-board fares open every door");
        }

        [Test]
        public void EachStepToAPlatformAddsTheSameFewTenthsOfASecond()
        {
            // A rail car with a 1,100 mm floor.
            TransitVehicleType car = Make(TransitMode.Metro, 2, 1300, true, floorMm: 1100, stepFree: false);
            float level = DwellModel.Seconds(car, 6, 6, 0, new StopBoarding(false, false, 1100));
            Assert.That(DwellModel.Seconds(car, 6, 6, 0, new StopBoarding(false, false, 1060)), Is.EqualTo(level).Within(Tolerance), "within 50 mm is level");
            Assert.That(DwellModel.StepsTo(car, 1100), Is.EqualTo(0));
            Assert.That(DwellModel.StepsTo(car, 1000), Is.EqualTo(1));
            Assert.That(DwellModel.StepsTo(car, 550), Is.EqualTo(4), "550 mm is three and a bit steps of 180");
            Assert.That(DwellModel.StepsTo(car, 1250), Is.EqualTo(1), "a platform above the floor is a step down");
            float low = DwellModel.Seconds(car, 6, 6, 0, new StopBoarding(false, false, 550));
            Assert.That(low, Is.GreaterThan(level));
            Assert.That(DwellModel.Seconds(car, 6, 6, 0, new StopBoarding(false, false, 100)), Is.GreaterThan(low), "the lower the platform, the more steps");
        }

        [Test]
        public void AStopWithoutAPlatformHeightKeepsTodaysStepFreeAnswer()
        {
            TransitVehicleType step = Make(TransitMode.Bus, 2, 900, false, floorMm: 330, stepFree: false);
            TransitVehicleType flat = Make(TransitMode.Bus, 2, 900, false, floorMm: 330, stepFree: true);
            Assert.That(DwellModel.StepsTo(step, null), Is.EqualTo(1));
            Assert.That(DwellModel.StepsTo(flat, null), Is.EqualTo(0));
            Assert.That(DwellModel.StepsTo(Make(TransitMode.HeavyRail, 2, 1300, true, floorMm: 1150, stepFree: false), null), Is.EqualTo(0), "a train meets its platform");
            Assert.That(DwellModel.StepsTo(step, 330), Is.EqualTo(0), "a kerb at the floor's height");
        }

        [Test]
        public void ScreenDoorsAddTheirTimeToTheFixedTime()
        {
            TransitVehicleType car = Make(TransitMode.Metro, 2, 1300, true);
            float plain = DwellModel.Seconds(car, 4, 4, 0);
            Assert.That(DwellModel.Seconds(car, 4, 4, 0, new StopBoarding(false, false, null, 6f)), Is.EqualTo(plain + 6f).Within(Tolerance));
            Assert.That(DwellModel.Seconds(car, 0, 0, 0, new StopBoarding(false, false, null, 6f)), Is.EqualTo(car.DoorSeconds + 6f).Within(Tolerance), "even when nobody gets on or off");
            Assert.That(PlatformRules.Default().Kind(PlatformKind.Metro).PsdDwellSeconds, Is.EqualTo(6f));
        }

        [Test]
        public void ThePlannedDwellFollowsTheBusiestHoursLoads()
        {
            TransitVehicleType small = Make(TransitMode.Bus, 2, 900, false, seats: 10, standing: 10);
            TransitVehicleType big = Make(TransitMode.Bus, 3, 1250, false, seats: 40, standing: 120);
            Assert.That(DwellModel.PlannedSeconds(big), Is.GreaterThan(DwellModel.PlannedSeconds(small)));
            Assert.That(DwellModel.PlannedSeconds(small), Is.GreaterThanOrEqualTo(DwellModel.MinimumSeconds(small)));
            Assert.That(DwellModel.PlannedSeconds(Make(TransitMode.HighSpeedRail, 2, 900, true)), Is.GreaterThanOrEqualTo(60f), "a high-speed stop is at least a minute");
            Assert.That(DwellModel.PlannedSeconds(Make(TransitMode.Metro, 3, 1300, true)), Is.GreaterThanOrEqualTo(15f));
            var screens = new StopBoarding(false, false, null, 6f);
            Assert.That(DwellModel.PlannedSeconds(big, screens), Is.GreaterThanOrEqualTo(DwellModel.PlannedSeconds(big)));
        }
    }
}
