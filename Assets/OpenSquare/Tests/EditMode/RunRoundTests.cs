using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A locomotive running round its coaches at a terminus (#427, #592;
    /// decision 8 of M13): which trains do, how long it takes with and
    /// without a run-round track, the trains a headway needs for it, and
    /// where the locomotive is drawn on its way round.
    /// </summary>
    public class RunRoundTests
    {
        [TearDown]
        public void TearDown() => RailRules.Current = null;

        static TransitVehicleType Hauled(TransitMode mode = TransitMode.HeavyRail) =>
            new TransitVehicleType { Id = "test.hauled", Mode = mode, Cars = 7, EndCars = 1 };

        [Test]
        public void EveryTrainHauledByALocomotiveRunsRoundButUnitsAndPushPullTrainsJustReverse()
        {
            Assert.That(RunRound.Needs(TransitVehicleCatalog.Type("intercity.loco")), Is.True, "the base game's intercity locomotive hauls its coaches");
            Assert.That(RunRound.Needs(Hauled(TransitMode.CommuterRail)), Is.True, "on every kind of railway, not only rack lines");
            Assert.That(RunRound.Needs(Hauled(TransitMode.RackRailway)), Is.True);

            Assert.That(RunRound.Needs(TransitVehicleCatalog.Type("commuter.emu4")), Is.False, "a multiple unit has a cab at each end");
            Assert.That(RunRound.Needs(TransitVehicleCatalog.Type("highspeed.8car")), Is.False, "a trainset has a power car at each end");
            TransitVehicleType pushPull = Hauled();
            pushPull.PushPull = true;
            Assert.That(RunRound.Needs(pushPull), Is.False, "a push-pull train has a driving trailer at the far end");
            TransitVehicleType pushing = Hauled(TransitMode.RackRailway);
            pushing.PushesUphill = true;
            Assert.That(RunRound.Needs(pushing), Is.False, "a pushing rack locomotive is already at the downhill end");
            Assert.That(RunRound.Needs(RailFreight.Train), Is.False, "not freight");
            Assert.That(RunRound.Needs(TransitVehicleCatalog.Type("bus.city")), Is.False);
            Assert.That(RunRound.Needs(null), Is.False);
        }

        [Test]
        public void WithoutARunRoundTrackTheTrainWaitsLonger()
        {
            Assert.That(RunRound.AtTerminus(Hauled(), hasLoop: true), Is.EqualTo(RunRound.Seconds));
            Assert.That(RunRound.AtTerminus(Hauled(), hasLoop: false), Is.EqualTo(RunRound.NoLoopSeconds));
            Assert.That(RunRound.NoLoopSeconds, Is.GreaterThan(RunRound.Seconds));
            Assert.That(RunRound.AtTerminus(TransitVehicleCatalog.Type("commuter.emu4"), false), Is.Zero);

            // Over a two-way line's round: one run-round at each end, the longer wait where there is no loop.
            Assert.That(RunRound.OverRound(Hauled(), 2, 0), Is.EqualTo(2 * RunRound.Seconds));
            Assert.That(RunRound.OverRound(Hauled(), 2, 1), Is.EqualTo(RunRound.Seconds + RunRound.NoLoopSeconds));
            Assert.That(RunRound.OverRound(Hauled(), 2, 5), Is.EqualTo(2 * RunRound.NoLoopSeconds));
            Assert.That(RunRound.OverRound(Hauled(), 1, 0), Is.Zero, "a loop line's trains go on round");
        }

        [Test]
        public void ATerminusHasARunRoundTrackWhereItsTrackIsNoSingleTrackSection()
        {
            var single = new HashSet<long> { 10, 11 };
            Assert.That(RunRound.HasLoop(new long[] { 10 }, single), Is.False, "a dead end on single track");
            Assert.That(RunRound.HasLoop(new long[] { 10, 12 }, single), Is.True, "a second track beside the platform");
            Assert.That(RunRound.HasLoop(new long[] { 12 }, single), Is.True, "a loop or a double track");
            Assert.That(RunRound.HasLoop(new long[0], single), Is.True, "a stop off the track is not warned of twice");
        }

        [Test]
        public void TheRunRoundCountsInTheTrainsAHeadwayNeeds()
        {
            var plain = new ServicePlan(TransitMode.HeavyRail, 3_000f, 2);
            var hauled = new ServicePlan(TransitMode.HeavyRail, 3_000f, 2, RunRound.OverRound(Hauled(), 2, 0));
            Assert.That(hauled.CycleSeconds, Is.EqualTo(plain.CycleSeconds + 2 * RunRound.Seconds).Within(1e-3));
            Assert.That(hauled.LayoverSeconds, Is.EqualTo(plain.LayoverSeconds), "the rest itself is the same");
            int headway = (int)plain.CycleSeconds / 4;
            Assert.That(hauled.VehiclesFor(headway), Is.GreaterThan(plain.VehiclesFor(headway)));

            // The fleet planner of the lines panel counts it too, and the longer wait at a terminus with no loop.
            var line = new LineGeometry { Mode = TransitMode.HeavyRail, RoundKm = 60, DrivingSeconds = 3_000, Calls = 10, Termini = 2 };
            Timetable t = Timetable.UrbanDefault();
            TransitVehicleType ic = TransitVehicleCatalog.Type("intercity.loco");
            TransitVehicleType unit = TransitVehicleCatalog.Type("commuter.emu4");
            FleetEstimate withLoops = FleetEstimate.For(ic, line, t);
            line.TerminiWithoutLoop = 1;
            FleetEstimate oneWithout = FleetEstimate.For(ic, line, t);
            float dwell = DwellModel.PlannedSeconds(ic);
            Assert.That(withLoops.CycleSeconds, Is.EqualTo(new ServicePlan(TransitMode.HeavyRail, 3_000f + 10 * dwell, 2, 0, stopSeconds: dwell).CycleSeconds + 2 * RunRound.Seconds).Within(1e-3));
            Assert.That(oneWithout.CycleSeconds - withLoops.CycleSeconds, Is.EqualTo(RunRound.NoLoopSeconds - RunRound.Seconds).Within(1e-3));
            FleetEstimate mu = FleetEstimate.For(unit, line, t);
            float muDwell = DwellModel.PlannedSeconds(unit);
            Assert.That(mu.CycleSeconds, Is.EqualTo(new ServicePlan(unit.Mode, 3_000f + 10 * muDwell, 2, 0, stopSeconds: muDwell).CycleSeconds).Within(1e-3), "a multiple unit just reverses");
        }

        [Test]
        public void TheLocomotiveCrossesToTheLoopRunsBackPastTheCoachesAndCouplesUpBehind()
        {
            const int cars = 4;
            const float car = 20f;
            RunRound.LocoPlace(0f, cars, car, out float along, out float aside, out bool turned);
            Assert.That((along, aside, turned), Is.EqualTo((0f, 0f, false)), "at the head of its train as it pulled in");

            RunRound.LocoPlace(RunRound.CrossShare * 0.5f, cars, car, out along, out aside, out turned);
            Assert.That(along, Is.Zero);
            Assert.That(aside, Is.EqualTo(0.5f).Within(1e-4), "crossing to the loop");

            RunRound.LocoPlace(0.5f, cars, car, out along, out aside, out turned);
            Assert.That(along, Is.EqualTo(cars * car * 0.5f).Within(1e-3), "half way back along the coaches");
            Assert.That(aside, Is.EqualTo(1f));
            Assert.That(turned, Is.True, "it leads back the other way");

            RunRound.LocoPlace(1f, cars, car, out along, out aside, out turned);
            Assert.That(along, Is.EqualTo(cars * car).Within(1e-3), "behind the last coach");
            Assert.That(aside, Is.Zero, "back on the platform track, coupled up");
            Assert.That(turned, Is.True);

            RunRound.LocoPlace(3f, cars, car, out along, out aside, out _);
            Assert.That((along, aside), Is.EqualTo((cars * car, 0f)), "it stays there until the train leaves");
        }

        [Test]
        public void ThePushPullTrainsOfThePacksSaySoAndTheHauledOnesRunRound()
        {
            RailRules.Current = RailRules.Default();
            Dictionary<string, AssetDefinition> us = Pack("core.vehicles-united-states");
            Assert.That(us["us-commuter-loco"].Spec.PushPull, Is.True, "a commuter train with a cab car");
            Assert.That(us["us-intercity-loco"].Spec.PushPull, Is.False);
            Assert.That(Pack("core.vehicles-switzerland")["ch-intercity-loco"].Spec.PushPull, Is.True);

            TransitVehicleType commuter = TransitVehicleCatalog.FromTrain("t.us-commuter", "t", TransitMode.CommuterRail, "core.vehicles-united-states/us-commuter-loco",
                us["us-commuter-loco"], "core.vehicles-united-states/us-bilevel-coach", us["us-bilevel-coach"]);
            TransitVehicleType intercity = TransitVehicleCatalog.FromTrain("t.us-intercity", "t", TransitMode.HeavyRail, "core.vehicles-united-states/us-intercity-loco",
                us["us-intercity-loco"], "core.vehicles-united-states/us-intercity-coach", us["us-intercity-coach"]);
            Assert.That(commuter.PushPull && !RunRound.Needs(commuter), Is.True);
            Assert.That(RunRound.Needs(intercity), Is.True);
        }

        static Dictionary<string, AssetDefinition> Pack(string id)
        {
            string folder = System.IO.Path.Combine(TransportContent.BasePackageFolder(), "..", id);
            var errors = new List<string>();
            using (Core.Modding.ModPackage package = Core.Modding.ModPackage.Open(folder))
            {
                Dictionary<string, AssetDefinition> pack = AssetDefinition.ReadAll(package, errors).ToDictionary(a => a.Id);
                Assert.That(errors, Is.Empty, string.Join("; ", errors));
                return pack;
            }
        }

        [Test]
        public void APushPullLocomotiveLeadsOutwardAndTrailsOnTheWayBack()
        {
            // A round of 1 2 3 4 3 2: the first terminus is place 0, the far one place 3.
            Assert.That(RunRound.PushPullLocoAtFront(-1, 3, false), Is.True, "from the depot");
            Assert.That(RunRound.PushPullLocoAtFront(0, 3, false), Is.True, "setting off from the first terminus");
            Assert.That(RunRound.PushPullLocoAtFront(2, 3, false), Is.True);
            Assert.That(RunRound.PushPullLocoAtFront(3, 3, false), Is.False, "setting off back from the far terminus");
            Assert.That(RunRound.PushPullLocoAtFront(5, 3, false), Is.False);
            Assert.That(RunRound.PushPullLocoAtFront(3, 3, true), Is.True, "standing at the far terminus it still faces the way it came");
            Assert.That(RunRound.PushPullLocoAtFront(0, 3, true), Is.False, "standing at the first terminus after the way back");
            Assert.That(RunRound.PushPullLocoAtFront(1, 0, false), Is.True, "a loop line has one terminus: it never reverses");
        }
    }
}
