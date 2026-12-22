using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Platform crowding (#1399, plan decision A14), free of Unity: the waiting area, the capacity from the bands with 35 %
    /// of the waiting on the busiest 25 %, the slower boarding, where an extra rider waits, the capacity in
    /// <see cref="StopQueues"/>, and the dwell it adds. Old stations (no area) and stops that are not platforms are unlimited.
    /// </summary>
    public class PlatformCrowdingTests
    {
        static readonly CrowdingRules Rules = new CrowdingRules();

        static Rider Rider(int line, int at, int count = 1)
        {
            var r = new Rider { Count = count };
            r.Legs.Add(new TransitLeg(line, at, at + 1));
            return r;
        }

        [Test]
        public void TheWaitingAreaLeavesOutTheDangerZoneAndTakesTheMeanWidthOfATaperedPlatform()
        {
            Assert.That(PlatformCrowding.WaitingArea(100f, 4f, 0f, 0.6f), Is.EqualTo(340f).Within(1e-3));
            Assert.That(PlatformCrowding.WaitingArea(100f, 4f, 2f, 0.6f), Is.EqualTo(240f).Within(1e-3), "mean of 4 and 2 m");
            Assert.That(PlatformCrowding.WaitingArea(100f, 0.4f, 0f, 0.6f), Is.EqualTo(0f), "a strip no wider than the danger zone holds nobody");
        }

        [Test]
        public void TheBusiestQuarterSetsTheCapacity()
        {
            // 100 m² : 25 m² hold 35 % of the people, so 0.28 m² each there at 25 / 0.28 / 0.35 = 255 people.
            Assert.That(PlatformCrowding.Capacity(100f, Rules), Is.EqualTo(255));
            Assert.That(PlatformCrowding.Capacity(0f, Rules), Is.EqualTo(int.MaxValue), "no area: no limit");
            Assert.That(PlatformCrowding.Band(100f, 255, Rules), Is.EqualTo(CrowdingBand.Crowded));
            Assert.That(PlatformCrowding.Band(100f, 256, Rules), Is.EqualTo(CrowdingBand.Full));
        }

        [Test]
        public void BoardingSlowsByBand()
        {
            // 100 m²: 25 m² / (0.35 n) is 0.93 m² at 76.8 people, 0.45 m² at 158.7.
            Assert.That(PlatformCrowding.Band(100f, 76, Rules), Is.EqualTo(CrowdingBand.Comfortable));
            Assert.That(PlatformCrowding.Band(100f, 100, Rules), Is.EqualTo(CrowdingBand.Slower));
            Assert.That(PlatformCrowding.Band(100f, 200, Rules), Is.EqualTo(CrowdingBand.Crowded));
            Assert.That(PlatformCrowding.ExtraBoardingSeconds(100f, 10, Rules), Is.EqualTo(0f));
            Assert.That(PlatformCrowding.ExtraBoardingSeconds(100f, 100, Rules), Is.EqualTo(Rules.SlowerExtraSeconds));
            Assert.That(PlatformCrowding.ExtraBoardingSeconds(100f, 200, Rules), Is.EqualTo(Rules.CrowdedExtraSeconds));
            Assert.That(PlatformCrowding.ExtraBoardingSeconds(0f, 5000, Rules), Is.EqualTo(0f), "no area: as before");
        }

        [Test]
        public void AnExtraRiderGoesToTheConcourseThenLeaves()
        {
            Assert.That(PlatformCrowding.Place(10, 9, 0, 0, 1), Is.EqualTo(WaitingPlace.Platform));
            Assert.That(PlatformCrowding.Place(10, 10, 5, 0, 1), Is.EqualTo(WaitingPlace.Concourse));
            Assert.That(PlatformCrowding.Place(10, 10, 5, 5, 1), Is.EqualTo(WaitingPlace.Leave), "concourse full");
            Assert.That(PlatformCrowding.Place(10, 10, 0, 0, 1), Is.EqualTo(WaitingPlace.Leave), "no concourse");
            Assert.That(PlatformCrowding.Place(10, 9, 0, 0, 2), Is.EqualTo(WaitingPlace.Leave), "a group does not split");
            Assert.That(PlatformCrowding.Place(int.MaxValue, 99999, 0, 0, 1), Is.EqualTo(WaitingPlace.Platform));
        }

        [Test]
        public void ARiderBeyondAFullPlatformWaitsInTheConcourseOrIsNotQueued()
        {
            var queues = new StopQueues();
            // 4 m²: capacity 4 * 0.25 / 0.35 / 0.28 = 10.
            queues.SetPlatform(1, 0, 77, 4f, 0f, Rules);
            for (int i = 0; i < 10; i++) Assert.That(queues.TryEnqueue(Rider(1, 0), 0), Is.EqualTo(WaitingPlace.Platform));
            Assert.That(queues.TryEnqueue(Rider(1, 0), 0), Is.EqualTo(WaitingPlace.Leave));
            Assert.That(queues.Waiting(1, 0), Is.EqualTo(10), "the one who left is not queued");
            Assert.That(queues.Load(77).Value.Band, Is.EqualTo(CrowdingBand.Crowded));

            // With a concourse of 20 m² (21 people at 0.93) the extras wait there and still board.
            queues.SetPlatform(1, 0, 77, 4f, 20f, Rules);
            Assert.That(queues.TryEnqueue(Rider(1, 0), 0), Is.EqualTo(WaitingPlace.Concourse));
            PlatformLoad load = queues.Load(77).Value;
            Assert.That(load.OnPlatform, Is.EqualTo(10));
            Assert.That(load.InConcourse, Is.EqualTo(1));
        }

        [Test]
        public void LinesAtOnePlatformShareItsRoom()
        {
            var queues = new StopQueues();
            queues.SetPlatform(1, 0, 5, 4f, 0f, Rules);
            queues.SetPlatform(2, 3, 5, 4f, 0f, Rules);
            for (int i = 0; i < 6; i++) queues.TryEnqueue(Rider(1, 0), 0);
            for (int i = 0; i < 4; i++) Assert.That(queues.TryEnqueue(Rider(2, 3), 0), Is.EqualTo(WaitingPlace.Platform));
            Assert.That(queues.TryEnqueue(Rider(2, 3), 0), Is.EqualTo(WaitingPlace.Leave), "10 wait for the two lines together");
            Assert.That(queues.Load(5).Value.OnPlatform, Is.EqualTo(10));
        }

        [Test]
        public void PlacesWithoutAPlatformAreNotLimited()
        {
            var queues = new StopQueues();
            for (int i = 0; i < 500; i++) Assert.That(queues.TryEnqueue(Rider(9, 2), 0), Is.EqualTo(WaitingPlace.Platform));
            Assert.That(queues.LoadAt(9, 2), Is.Null);
            Assert.That(queues.CrowdingSecondsAt(9, 2), Is.EqualTo(0f));
            queues.SetPlatform(9, 2, 1, 0f, 0f, Rules); // legacy platform: no area
            Assert.That(queues.LoadAt(9, 2), Is.Null);
        }

        [Test]
        public void ClosingALineFreesItsPlatformPlaces()
        {
            var queues = new StopQueues();
            queues.SetPlatform(1, 0, 5, 4f, 0f, Rules);
            queues.TryEnqueue(Rider(1, 0), 0);
            queues.RemoveLine(1);
            Assert.That(queues.Load(5), Is.Null);
        }

        [Test]
        public void ACrowdedPlatformAddsToTheDwellOfEachBoarding()
        {
            TransitVehicleType bus = TransitVehicleCatalog.DefaultFor(TransitMode.Bus);
            float plain = DwellModel.Seconds(bus, 0, 10, 0, new StopBoarding(false, false));
            float crowded = DwellModel.Seconds(bus, 0, 10, 0, new StopBoarding(false, false, null, 0f, 0f, 0.5f));
            Assert.That(crowded - plain, Is.EqualTo(5f).Within(1e-3), "ten boardings, half a second each");
            Assert.That(new StopBoarding(false, false, null, 0f, 0f, 0.5f).Any, Is.True);
        }

        [Test]
        public void ServeBoardsAtTheCrowdedPlatformAsBefore()
        {
            var queues = new StopQueues();
            queues.SetPlatform(1, 0, 5, 4f, 0f, Rules);
            for (int i = 0; i < 3; i++) queues.TryEnqueue(Rider(1, 0), 0);
            TransitVehicleType bus = TransitVehicleCatalog.DefaultFor(TransitMode.Bus);
            var load = new VehicleLoad();
            StopCall call = Boarding.Serve(bus, load, queues, 1, 0, 10, new System.Collections.Generic.List<Rider>());
            Assert.That(call.Boarded, Is.EqualTo(3));
            Assert.That(queues.Load(5).Value.OnPlatform, Is.EqualTo(0));
        }
    }
}
