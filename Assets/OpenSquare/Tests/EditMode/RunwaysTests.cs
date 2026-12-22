using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Several runways (issue #1419): how two runways work together by ICAO's
    /// spacing (decision AC11), their designators, the wake gaps (RECAT-EU and
    /// ICAO), what a second runway adds to an airport's movements, the checks,
    /// and flights using each runway for what it is set to, saved and kept
    /// when a runway goes.
    /// </summary>
    public class RunwaysTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static readonly FlightBounds Bounds = new FlightBounds(-3000, -3000, 3000, 3000);

        /// <summary>A 3 km runway along X, its centre line <paramref name="z"/> metres north, its west end <paramref name="shift"/> metres east.</summary>
        static Runway Along(double z, RunwayUse use = RunwayUse.Mixed, double shift = 0, int id = 0)
        {
            var r = new Runway(-1500 + shift, z, 1500 + shift, z, 10) { Use = use, Id = id };
            return r;
        }

        // ---------------------------------------------------------------- pairs

        [Test]
        public void ParallelsWorkTogetherByTheirSpacing()
        {
            Runway a = Along(0);
            Assert.AreEqual(RunwayLink.Independent, RunwayLayout.Pair(a, Along(-1100)).Link);
            Assert.AreEqual(RunwayLink.Independent, RunwayLayout.Pair(a, Along(-1035)).Link, "1 035 m: independent approaches");
            Assert.AreEqual(RunwayLink.Dependent, RunwayLayout.Pair(a, Along(-950)).Link);
            Assert.AreEqual(RunwayLink.Departures, RunwayLayout.Pair(a, Along(-800)).Link);
            Assert.AreEqual(RunwayLink.Close, RunwayLayout.Pair(a, Along(-400)).Link);
            Assert.AreEqual(RunwayLink.TooClose, RunwayLayout.Pair(a, Along(-150)).Link, "under 210 m for code 3 and 4");
            RunwayPair p = RunwayLayout.Pair(a, Along(-950));
            Assert.IsTrue(p.Parallel);
            Assert.AreEqual(950, p.SeparationM, 1e-6);
        }

        [Test]
        public void SegregatedUseNeedsLessWithTheArrivalThresholdStaggeredTowardsTheArrivals()
        {
            // Level thresholds: 760 m.
            Assert.AreEqual(RunwayLink.Segregated, RunwayLayout.Pair(Along(0, RunwayUse.Arrivals), Along(-800, RunwayUse.Departures)).Link);
            Assert.AreEqual(RunwayLink.Close, RunwayLayout.Pair(Along(0, RunwayUse.Arrivals), Along(-500, RunwayUse.Departures)).Link);
            // The departure runway's threshold 1 500 m on in the landing direction: 760 - 10 x 30 = 460 m.
            RunwayPair staggered = RunwayLayout.Pair(Along(0, RunwayUse.Arrivals), Along(-500, RunwayUse.Departures, 1500));
            Assert.AreEqual(RunwayLink.Segregated, staggered.Link);
            Assert.AreEqual(1500, staggered.StaggerM, 1e-6);
            Assert.AreEqual(460, staggered.SegregatedNeedM, 1e-6);
            // The other way round the arrival threshold is the farther: 760 + 300.
            RunwayPair away = RunwayLayout.Pair(Along(0, RunwayUse.Arrivals), Along(-1000, RunwayUse.Departures, -1500));
            Assert.AreEqual(1060, new RunwayRules().SegregatedM(-1500), 1e-6);
            Assert.AreEqual(RunwayLink.Dependent, away.Link, "1 000 m: not enough for segregated use, so dependent");
            Assert.AreEqual(300, new RunwayRules().SegregatedM(10_000), "never under 300 m");
        }

        [Test]
        public void CrossingAndConvergingRunwaysAreToldApart()
        {
            Runway a = Along(0);
            var crossing = new Runway(0, -1200, 0, 1200, 10);
            Assert.AreEqual(RunwayLink.Crossing, RunwayLayout.Pair(a, crossing).Link);
            var open = new Runway(1800, 200, 3500, 1500, 10);
            Assert.AreEqual(RunwayLink.Converging, RunwayLayout.Pair(a, open).Link, "an open V within 1 035 m");
            var far = new Runway(0, 3000, 0, 5000, 10);
            Assert.AreEqual(RunwayLink.Independent, RunwayLayout.Pair(a, far).Link);
            Assert.IsTrue(RunwayLayout.SharesGround(RunwayLink.Crossing));
            Assert.IsFalse(RunwayLayout.SharesGround(RunwayLink.Dependent));
            Assert.AreEqual(-1, RunwayLayout.ArrivalGapAcrossS(RunwayLink.Segregated));
            Assert.AreEqual(new RunwayRules().CrossingArrivalGapS, RunwayLayout.ArrivalGapAcrossS(RunwayLink.Crossing));
        }

        [Test]
        public void ParallelsShareADesignatorLeftToRight()
        {
            // Heading 90 from end A: the runway to the south is on the right.
            var north = new AirportRunway(0, 0, 90, 3000, 45, 10, 10);
            var south = new AirportRunway(0, -1200, 90, 3000, 45, 10, 10);
            var cross = new AirportRunway(0, 0, 0, 2000, 45, 10, 10);
            string[,] n = RunwayLayout.Designators(new[] { north, south, cross });
            Assert.AreEqual("09L", n[0, 0]);
            Assert.AreEqual("27R", n[0, 1]);
            Assert.AreEqual("09R", n[1, 0]);
            Assert.AreEqual("27L", n[1, 1]);
            Assert.AreEqual("36", n[2, 0]);
            Assert.AreEqual("18", n[2, 1]);
        }

        // ---------------------------------------------------------------- wake

        static AircraftDesign Light => AircraftDesign.Derive(11, 8.3, 4, 0, 65, 500, 1, null);
        static AircraftDesign Wide => AircraftDesign.Derive(64.75, 66.8, 325, 20, 140, 2_800, 0, null);
        static AircraftDesign Narrow => AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);

        [Test]
        public void WakeGapsGrowBehindHeavierPlanes()
        {
            Assert.AreEqual(WakeGroup.B, WakeSeparation.GroupOf(Wide));
            Assert.AreEqual(WakeGroup.D, WakeSeparation.GroupOf(Narrow));
            Assert.AreEqual(WakeGroup.F, WakeSeparation.GroupOf(Light));
            Assert.AreEqual(7, WakeSeparation.ArrivalNm(Wide, Light, true), "RECAT-EU: F behind B, 7 NM");
            Assert.AreEqual(4, WakeSeparation.ArrivalNm(Wide, Narrow, true));
            Assert.AreEqual(0, WakeSeparation.ArrivalNm(Narrow, Wide, true), "a lighter leader: the radar minimum");
            Assert.AreEqual(5, WakeSeparation.ArrivalNm(Wide, Narrow, false), "ICAO: medium behind heavy 5 NM");
            Assert.AreEqual(140, WakeSeparation.DepartureS(Wide, Light, true));
            Assert.That(WakeSeparation.MeanArrivalGapS(new[] { Wide, Light }, 60), Is.GreaterThan(WakeSeparation.MeanArrivalGapS(new[] { Narrow }, 60)));
        }

        [Test]
        public void RunwayRulesComeFromTheirSubTable()
        {
            var rules = new AerodromeRules();
            rules.Apply("runways.independent_approaches_m", "1310");
            rules.Apply("runways.recat", "false");
            Assert.AreEqual(1310, rules.Runways.IndependentApproachesM);
            Assert.IsFalse(rules.Runways.Recat);
            AerodromeRules copy = rules.Clone();
            copy.Runways.IndependentApproachesM = 900;
            Assert.AreEqual(1310, rules.Runways.IndependentApproachesM, "a copy has its own sub-table");
            Assert.AreEqual(RunwayLink.Dependent, RunwayLayout.Pair(Along(0), Along(-1100), true, rules.Runways).Link);
            Assert.Throws<System.FormatException>(() => rules.Apply("runways.no_such_field", "1"));
            Assert.Throws<System.FormatException>(() => rules.Apply("runways.gain_close_pct", "200"));
        }

        // ---------------------------------------------------------------- movements

        [Test]
        public void ASecondRunwayAddsByHowItWorksWithTheFirst()
        {
            var own = new[] { 30.0, 30.0 };
            int[] gains = new int[2];
            Assert.AreEqual(30 + 27, RunwayLayout.Movements(new[] { Along(0), Along(-1100) }, own, gains), 1e-6);
            CollectionAssert.AreEqual(new[] { 100, 90 }, gains);
            Assert.AreEqual(30 + 15, RunwayLayout.Movements(new[] { Along(0), Along(-950) }, own), 1e-6, "dependent: half");
            Assert.AreEqual(30 + 3, RunwayLayout.Movements(new[] { Along(0), Along(-400) }, own), 1e-6, "close: a tenth");
            Assert.AreEqual(30, RunwayLayout.Movements(new[] { Along(0), Along(-100) }, own), 1e-6, "too close: nothing");
            Assert.AreEqual(30 + 9, RunwayLayout.Movements(new[] { Along(0), new Runway(0, -1200, 0, 1200, 10) }, own), 1e-6, "crossing: 30 %");
        }

        static (Airport airport, AirportLayout layout) Preset(string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            var rw = new AirportRunway(0, 0, 90, AirportPresets.ClampRunway(p, 0), 45, 20, 20);
            var a = new Airport { TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
            return (a, a.Layout);
        }

        static AirportPart RunwayPart(float z, float length = 2_500f)
        {
            var part = new AirportPart { Kind = AirportPartKind.Runway };
            part.Points.Add((-length / 2, z));
            part.Points.Add((length / 2, z));
            return part;
        }

        /// <summary>The side away from the preset's buildings: the opposite of where its terminal stands.</summary>
        static float FarSide(Airport a)
        {
            AirportPart terminal = a.Plan.First(AirportPartKind.Terminal);
            return terminal != null && terminal.At.z > 0 ? -1f : 1f;
        }

        [Test]
        public void AnAirportMayHaveSeveralRunways()
        {
            (Airport a, AirportLayout _) = Preset("international");
            AirportCapacity one = a.Capacity;
            Assert.AreEqual(1, one.Runways);
            float side = FarSide(a);
            AirportPart second = RunwayPart(side * 1_200f);
            a.Plan.Add(second);
            a.Invalidate();
            List<AirportFinding> found = AirportReview.Check(a.Layout);
            Assert.IsFalse(found.Any(f => f.Message.Contains("only one runway")), string.Join("; ", found));
            Assert.IsFalse(found.Any(f => f.Message.Contains("too close side by side")), string.Join("; ", found));
            Assert.AreEqual(2, a.Layout.Runways.Count);
            Assert.AreEqual(4, a.Layout.RunwayEnds.Count);
            AirportCapacity two = a.Capacity;
            Assert.AreEqual(2, two.Runways);
            Assert.That(two.RunwayMovementsPerHour, Is.GreaterThan(one.RunwayMovementsPerHour), "an independent parallel adds");
            Airfield f2 = a.ToAirfield();
            Assert.AreEqual(2, f2.Runways.Count);
            Assert.AreEqual(second.Id, f2.Runways[1].Id, "the flights know a runway by its part's id");
            Assert.AreEqual(2, a.ToSite().Runways);

            // A parallel 100 m off is refused.
            second.Points[0] = (second.Points[0].x, side * 100f);
            second.Points[1] = (second.Points[1].x, side * 100f);
            a.Invalidate();
            Assert.IsTrue(AirportReview.Check(a.Layout).Any(f => f.Level == FindingLevel.Refuse && f.Message.Contains("too close side by side")));
        }

        [Test]
        public void ARunwayIsTakenOutOfUseForWhatItIsNotSetTo()
        {
            (Airport a, AirportLayout _) = Preset("international");
            a.Plan.First(AirportPartKind.Runway).Use = RunwayUse.Departures;
            a.Invalidate();
            Assert.IsTrue(AirportReview.Check(a.Layout).All(f => !f.Message.Contains("No runway takes arrivals")), "one runway: the use is not checked");
            AirportPart second = RunwayPart(FarSide(a) * 1_200f);
            second.Use = RunwayUse.Departures;
            a.Plan.Add(second);
            a.Invalidate();
            Assert.IsTrue(AirportReview.Check(a.Layout).Any(f => f.Message.Contains("No runway takes arrivals")));
        }

        // ---------------------------------------------------------------- flights

        /// <summary>Two 3 km runways 1 100 m apart, the north one for arrivals and the south one for departures, four stands north of both.</summary>
        static Airfield TwoRunwayField()
        {
            var f = new Airfield(7);
            f.Runways.Add(Along(0, RunwayUse.Arrivals, 0, 11));
            f.Runways.Add(Along(-1100, RunwayUse.Departures, 0, 12));
            foreach (double x in new[] { -150.0, -50.0, 50.0, 150.0 }) f.Stands.Add(new Stand(x, 10, 300, 0));
            f.Taxiway.Add(new FlightPoint(-1400, 10, 150));
            f.Taxiway.Add(new FlightPoint(1400, 10, 150));
            f.MovementsPerHour = 20;
            return f;
        }

        static AircraftType Jet() => new AircraftType { Key = 1, FullId = "test/jet", TurnaroundSeconds = 900 };

        [Test]
        public void ArrivalsAndDeparturesKeepToTheirRunways()
        {
            Airfield f = TwoRunwayField();
            var fields = new[] { f };
            var types = new[] { Jet() };
            var traffic = new AirTraffic { Seed = 3 };
            var landedOn = new HashSet<int>();
            var tookOffFrom = new HashSet<int>();
            for (double t = 0; t < 3 * 3600; t += 0.5)
            {
                traffic.Step(0.5, fields, types, Bounds);
                foreach (Aircraft p in traffic.Aircraft)
                {
                    if (p.Phase == FlightPhase.Landing) landedOn.Add(p.Runway);
                    if (p.Phase == FlightPhase.TakeOffRoll) tookOffFrom.Add(p.Runway);
                }
            }

            Assert.That(traffic.Landings, Is.GreaterThan(0));
            Assert.That(traffic.TakeOffs, Is.GreaterThan(0));
            CollectionAssert.AreEquivalent(new[] { 0 }, landedOn, "landings on the arrivals runway");
            CollectionAssert.AreEquivalent(new[] { 1 }, tookOffFrom, "take-offs from the departures runway");
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        [Test]
        public void RunwaysAreSavedByIdAndARunwayTakenAwayMovesItsPlanes()
        {
            Airfield f = TwoRunwayField();
            var types = new[] { Jet() };
            var traffic = new AirTraffic { Seed = 3 };
            for (double t = 0; t < 1800; t += 0.5) traffic.Step(0.5, new[] { f }, types, Bounds);
            AirTraffic.AirfieldState s = traffic.StateOf(7);
            CollectionAssert.AreEqual(new[] { 11, 12 }, s.Runways.Select(r => r.Id).ToArray());

            byte[] saved = Bytes(traffic);
            var back = new AirTraffic();
            using (var r = new BinaryReader(new MemoryStream(saved))) back.Read(r, AirTraffic.FormatVersion);
            CollectionAssert.AreEqual(Bytes(traffic), Bytes(back), "a save reads back the same");
            CollectionAssert.AreEqual(new[] { 11, 12 }, back.StateOf(7).Runways.Select(r => r.Id).ToArray());

            // The arrivals runway goes: the departures runway is now the only one, and every plane uses it.
            var after = new Airfield(7);
            after.Runways.Add(Along(-1100, RunwayUse.Mixed, 0, 12));
            after.Stands.AddRange(f.Stands);
            after.Taxiway.AddRange(f.Taxiway);
            after.MovementsPerHour = 20;
            back.Step(0.5, new[] { after }, types, Bounds);
            CollectionAssert.AreEqual(new[] { 12 }, back.StateOf(7).Runways.Select(r => r.Id).ToArray());
            Assert.IsTrue(back.Aircraft.All(p => p.Runway == 0));
            for (double t = 0; t < 1800; t += 0.5) back.Step(0.5, new[] { after }, types, Bounds);
            Assert.That(back.Landings, Is.GreaterThan(traffic.Landings), "it still lands planes");
        }
    }
}
