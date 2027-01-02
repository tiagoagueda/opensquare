using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Real maps' reservoirs keep to their mapped lakes, and a new city's first day has no alarm without a cause (#1780).</summary>
    public class MapLakeHoldTests
    {
        const int N = 101;
        const float Cell = 10f, Full = 15f;
        const long Now = GameCalendar.MsPerDay * 400;

        // A lake on a shelf (samples 40..60 each way) between hills. A brook leaves it east, where the mapped wall stands.
        // West its shore is a gap down to a wide plain, as elevation data shows a second dam that is not mapped.
        static bool InLake(int i, int j) => i >= 40 && i <= 60 && j >= 40 && j <= 60;

        static float Closed(int i, int j)
        {
            if (InLake(i, j)) return 13f;
            if (i > 60 && Math.Abs(j - 50) <= 2) return 14f - (i - 61) * 0.2f;
            return 30f;
        }

        static float Open(int i, int j)
        {
            if (i < 25) return 1f;
            if (i < 40 && Math.Abs(j - 50) <= 1) return 14f - (40 - i) * 0.5f;
            return Closed(i, j);
        }

        static float Lake(int i, int j) => InLake(i, j) ? Full : float.NaN;
        static float Dry(int i, int j) => float.NaN;

        static MapDamSite Site() => new MapDamSite
        {
            OsmId = 13, Kind = "dam", Name = "Lake", ReservoirId = 1, Xs = new[] { 620f, 620f }, Zs = new[] { 450f, 550f }, FullLevel = Full, FlowX = 1f, FlowZ = 0f,
        };

        static DamPlan Plan(Func<int, int, float> ground, Func<int, int, float> water) =>
            OsmDams.Plan(Site(), N, N, 0f, 0f, Cell, ground, new StandInGround(), double.NaN, water);

        const double LakeM2 = 21 * 21 * Cell * Cell;

        [Test]
        public void AReservoirWithASecondLowShoreKeepsToItsMappedLake()
        {
            DamPlan before = Plan(Open, null);
            Assert.That(before.Reason, Is.Null);
            Assert.That(before.AreaM2, Is.GreaterThan(5 * LakeM2), "the fault: through the gap in the west it covers the plain");

            DamPlan plan = Plan(Open, Lake);
            Assert.That(plan.Reason, Is.Null, "the dam stands");
            Assert.That(plan.AreaM2, Is.EqualTo(LakeM2).Within(LakeM2 * 0.1));
            Assert.That(plan.StoredM3, Is.LessThan(LakeM2 * 2.1));
            Assert.That(plan.Drowns(10, 50), Is.False, "the plain is dry");
            Assert.That(plan.Drowns(45, 45), Is.True);
            Assert.That(plan.ReachesEdge, Is.False);
            Assert.That(plan.Shore, Is.Not.Empty);
            Assert.That(plan.Wall, Has.No.Member(plan.Shore[0]), "the wall is drawn as it was");
        }

        [Test]
        public void AReservoirItsValleyHoldsIsLeftAsItIs()
        {
            DamPlan before = Plan(Closed, null), plan = Plan(Closed, Lake);
            Assert.That(plan.Reason, Is.Null);
            Assert.That(plan.Shore, Is.Empty);
            Assert.That(plan.AreaM2, Is.EqualTo(before.AreaM2));
            Assert.That(plan.StoredM3, Is.EqualTo(before.StoredM3));
            Assert.That((plan.SeedI, plan.SeedJ), Is.EqualTo((before.SeedI, before.SeedJ)));
        }

        [Test]
        public void ADitchByTheWallIsNotTakenForTheLake()
        {
            // The mapped lake ends short of the wall; a ditch with water a metre lower lies between them.
            float Water(int i, int j) => i == 60 && j >= 48 && j <= 52 ? Full - 1f : i < 59 ? Lake(i, j) : float.NaN;
            DamPlan before = Plan(Closed, null), closed = Plan(Closed, Water), open = Plan(Open, Water);
            Assert.That(closed.Reason, Is.Null);
            Assert.That(closed.Shore, Is.Empty);
            Assert.That(closed.AreaM2, Is.EqualTo(before.AreaM2));
            Assert.That(open.Reason, Is.Null);
            Assert.That(open.AreaM2, Is.EqualTo(LakeM2).Within(LakeM2 * 0.15));
        }

        [Test]
        public void ASpreadingReservoirWithNoMappedLakeIsNoDam()
        {
            Assert.That(Plan(Open, Dry).Reason, Is.Not.Null);
        }

        static Dam Built(DamWorks works, PlayWater water, DamPlan plan)
        {
            Dam dam = works.Add(plan, Now - plan.BuildDays * GameCalendar.MsPerDay, startFull: true);
            works.Step(Now, 3600, water, d => (0.01, 0.01), null);
            return dam;
        }

        [Test]
        public void TheGamesReservoirKeepsToTheLakeAndItsShoreIsSaved()
        {
            var water = new PlayWater(N, N, 0f, 0f, Cell, Open);
            var works = new DamWorks();
            Dam dam = Built(works, water, Plan(Open, Lake));
            Assert.That(water.Get(dam.BodyId).Table.AreaAt(Full), Is.EqualTo(LakeM2).Within(LakeM2 * 0.1));
            Assert.That(water.BodyAt(10, 50), Is.EqualTo(0));

            var stream = new MemoryStream();
            works.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var back = new DamWorks();
            back.Read(new BinaryReader(stream));
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
            Assert.That(back.Dams[0].Shore, Is.EqualTo(dam.Shore));
            Assert.That(back.Dams[0].Wall, Is.EqualTo(dam.Wall));
        }

        [Test]
        public void ARunningGamesSpreadReservoirGoesBackToItsLake()
        {
            var water = new PlayWater(N, N, 0f, 0f, Cell, Open);
            var works = new DamWorks();
            Dam dam = Built(works, water, Plan(Open, null));
            Assert.That(water.BodyAt(10, 50), Is.EqualTo(dam.BodyId), "the plain is drowned");

            MapLakeHold hold = MapLakeHold.Of(dam, water, Open, Lake);
            Assert.That(hold.Spreads && hold.Held, Is.True);
            works.HoldToLake(dam, hold, water);
            works.Step(Now + GameCalendar.MsPerHour, 3600, water, d => (0.01, 0.01), null);
            Assert.That(water.BodyAt(10, 50), Is.EqualTo(0));
            Assert.That(water.BodyAt(50, 50), Is.EqualTo(dam.BodyId));
            Assert.That(dam.VolumeM3, Is.LessThanOrEqualTo(LakeM2 * 2.1));
            Assert.That(dam.FullPermille, Is.GreaterThan(900), "as full as it was");
            Assert.That(MapLakeHold.Of(dam, water, Open, Lake).Spreads, Is.False, "once is enough");
        }

        [Test]
        public void ANewCitysRealDamLetsNothingLargeDownTheRiver()
        {
            var water = new PlayWater(N, N, 0f, 0f, Cell, Open);
            var works = new DamWorks();
            DamPlan plan = Plan(Open, Lake);
            Dam dam = works.Add(plan, Now - plan.BuildDays * GameCalendar.MsPerDay, startFull: true);
            OsmDams.StartOnItsRules(dam, plan, Now);
            works.Step(Now, 3600, water, d => (0.01, 0.01), null);
            Assert.That(dam.Stage, Is.EqualTo(DamStage.Operating));
            Assert.That(dam.FullPermille, Is.EqualTo(dam.Rules.TargetAt(Now)).Within(15));
            Assert.That(dam.ReleaseM3s, Is.LessThan(0.03));
        }

        // ---- the independent review's ground: 161 samples of 10 m, a lake on samples 80..100 by 40..60

        const int M = 161;

        static bool Upper(int i, int j) => i >= 80 && i <= 100 && j >= 40 && j <= 60;
        static bool Lower(int i, int j) => i >= 20 && i <= 40 && j >= 40 && j <= 60;

        static MapDamSite UpperSite(float full, float tag = float.NaN) => new MapDamSite
        {
            OsmId = 1, Kind = "dam", ReservoirId = 1, Xs = new[] { 1020f, 1020f }, Zs = new[] { 450f, 550f }, FullLevel = full, FlowX = 1f, FlowZ = 0f, HeightM = tag,
        };

        static DamPlan PlanM(MapDamSite site, Func<int, int, float> ground, Func<int, int, float> water) =>
            OsmDams.Plan(site, M, M, 0f, 0f, Cell, ground, new StandInGround(), double.NaN, water);

        static Dam Placed(DamWorks works, DamPlan plan) => works.Add(plan, Now - plan.BuildDays * GameCalendar.MsPerDay, startFull: true);

        static void Steps(DamWorks works, PlayWater water, int from, int hours)
        {
            for (int h = from; h < from + hours; h++) works.Step(Now + h * GameCalendar.MsPerHour, 3600, water, d => (d.StandInMeanM3s, d.StandInMeanM3s), null);
        }

        [TestCase(5f)]
        [TestCase(15f)]
        public void ASoundDamWhoseFullLevelIsNotTheWatersStandsAndStays(float tag)
        {
            // A closed valley whose floor falls 9 m a sample below the wall, far more than the height tag says.
            float Ground(int i, int j) => Upper(i, j) ? 63f : i > 100 && Math.Abs(j - 50) <= 2 ? (i <= 102 ? 64f : 64f - (i - 102) * 9f) : 90f;
            float Water(int i, int j) => Upper(i, j) ? 65f : float.NaN;
            DamPlan before = PlanM(UpperSite(65f, tag), Ground, null), plan = PlanM(UpperSite(65f, tag), Ground, Water);
            Assert.That(before.Reason, Is.Null);
            Assert.That(before.FullLevel, Is.LessThan(64f), "the case: more than a metre under the mapped water");
            Assert.That(plan.Reason, Is.Null);
            Assert.That(plan.Shore, Is.Empty);
            Assert.That(plan.AreaM2, Is.EqualTo(before.AreaM2));

            var water = new PlayWater(M, M, 0f, 0f, Cell, Ground);
            var works = new DamWorks();
            Dam dam = Placed(works, before);
            Steps(works, water, 0, 1);
            Assert.That(MapLakeHold.Repair(works, d => true, water, Ground, Water, Now), Is.Empty);
            Assert.That(works.Dams, Has.Member(dam));
        }

        [Test]
        public void OnLoadADamGoesOnlyWhenItCoversMuchDryLand()
        {
            // The lake is not on the map. In the closed valley the reservoir covers 4 ha: it stays. Over the plain it goes.
            foreach (bool open in new[] { false, true })
            {
                Func<int, int, float> ground = open ? Open : (Func<int, int, float>)Closed;
                var water = new PlayWater(N, N, 0f, 0f, Cell, ground);
                var works = new DamWorks();
                Dam dam = Built(works, water, Plan(ground, null));
                List<(Dam dam, MapLakeHold.Mended what)> done = MapLakeHold.Repair(works, d => true, water, ground, Dry, Now);
                Assert.That(works.Dams.Count, Is.EqualTo(open ? 0 : 1));
                Assert.That(done.Count, Is.EqualTo(open ? 1 : 0));
                if (open) Assert.That(done[0].what, Is.EqualTo(MapLakeHold.Mended.Gone));

                Dam players = Built(works, water, Plan(ground, null));
                MapLakeHold.Repair(works, d => false, water, ground, Dry, Now);
                Assert.That(works.Dams, Has.Member(players), "the player's own dam is not looked at");
            }
        }

        [Test]
        public void ADamWhoseLakeLayUnderTheFalseFloodIsFilledAgain()
        {
            // The upper lake (45 m) runs west down over the lower one (15 m), which has its own dam.
            float Ground(int i, int j)
            {
                if (Upper(i, j)) return 43f;
                if (i > 100 && Math.Abs(j - 50) <= 2) return 44f - (i - 101) * 0.2f;
                if (i < 80 && i > 40 && Math.Abs(j - 50) <= 1) return 44f - (80 - i) * 0.5f;
                if (Lower(i, j)) return 13f;
                return j < 40 && Math.Abs(i - 30) <= 2 ? 14f - (39 - j) * 0.2f : 60f;
            }

            float Water(int i, int j) => Upper(i, j) ? 45f : Lower(i, j) ? 15f : float.NaN;
            var lowerSite = new MapDamSite { OsmId = 2, Kind = "dam", ReservoirId = 2, Xs = new[] { 250f, 350f }, Zs = new[] { 380f, 380f }, FullLevel = 15f, FlowX = 0f, FlowZ = -1f, HeightM = float.NaN };
            var water = new PlayWater(M, M, 0f, 0f, Cell, Ground);
            var works = new DamWorks();
            Dam upper = Placed(works, PlanM(UpperSite(45f), Ground, null)), lower = Placed(works, PlanM(lowerSite, Ground, null));
            Steps(works, water, 0, 48);
            Assert.That(lower.FullVolumeM3, Is.EqualTo(0), "the case: it has no water of its own");

            double inflow = upper.InflowM3s;
            MapLakeHold.Repair(works, d => true, water, Ground, Water, Now + 48 * GameCalendar.MsPerHour);
            Assert.That(upper.ReleaseM3s, Is.EqualTo(inflow), "the river below does not run dry");
            Steps(works, water, 48, 1);
            Assert.That(upper.FullVolumeM3, Is.LessThan(100_000));
            Assert.That(lower.FullVolumeM3, Is.GreaterThan(80_000));
            Assert.That(lower.FullPermille, Is.GreaterThanOrEqualTo(lower.TargetPermille));
            Assert.That(lower.Drought, Is.False);
            Assert.That(lower.Stage, Is.EqualTo(DamStage.Operating));
        }

        [Test]
        public void AReleaseAboutTheLeastIsOneWarning()
        {
            var water = new PlayWater(N, N, 0f, 0f, Cell, Closed);
            var works = new DamWorks();
            Dam dam = Placed(works, Plan(Closed, null));
            dam.Rules.Mode = DamMode.Conserve;
            var safety = new DamSafetyWorks();
            int warned = 0, lifted = 0;
            void Hours(int from, int to, Func<int, double> flow)
            {
                for (int h = from; h < to; h++)
                {
                    double q = flow(h);
                    safety.Attach(works, d => (0.05, 0d));
                    works.Step(Now + h * GameCalendar.MsPerHour, 3600, water, d => (q, 0.05), null);
                    foreach (DamAlertEvent e in DamAlerts.Step(works, null, Cell, null))
                    {
                        if (e.Kind == DamAlertKind.Release) warned++;
                        if (e.Kind == DamAlertKind.ReleaseOver) lifted++;
                    }
                }
            }

            Hours(0, 240, h => h < 2 ? 0.05 : 1 + 0.05 * Math.Sin(h * Math.PI / 2 + 0.3));
            Assert.That((warned, lifted), Is.EqualTo((1, 0)));
            Hours(240, 480, h => 0.05);
            Assert.That((warned, lifted), Is.EqualTo((1, 1)));
        }

        [Test]
        public void ARealDamWorksFromTheFirstStepThoughTheGamesGroundIsFiner()
        {
            // The shore detail makes the game's reservoir 5 % larger than the plan's.
            float Finer(int i, int j) => InLake(i, j) ? 12.9f : Closed(i, j);
            var water = new PlayWater(N, N, 0f, 0f, Cell, Finer);
            var works = new DamWorks();
            DamPlan plan = Plan(Closed, Lake);
            Dam dam = Placed(works, plan);
            OsmDams.StartOnItsRules(dam, plan, Now);
            Steps(works, water, 0, 1);
            Assert.That(dam.FullVolumeM3, Is.GreaterThan(plan.StoredM3 * 1.03));
            Assert.That(dam.Stage, Is.EqualTo(DamStage.Operating));
            Assert.That(dam.FullPermille, Is.EqualTo(dam.Rules.TargetAt(Now)).Within(15));
        }

        [Test]
        public void TheLandslideWatchNeedsRainInTheGround()
        {
            Assert.That(LandslideTriggers.Watch(false, 1.01f, 0f), Is.False, "a steep dry slope");
            Assert.That(LandslideTriggers.Watch(false, 1.01f, 5f), Is.False, "a shower soaks no hillside");
            Assert.That(LandslideTriggers.Watch(false, 1.01f, 20f), Is.True);
            Assert.That(LandslideTriggers.Watch(true, 1.05f, 20f), Is.True);
            Assert.That(LandslideTriggers.Watch(true, 1.05f, 12f), Is.True, "it stands while the ground drains");
            Assert.That(LandslideTriggers.Watch(true, 1.05f, 0.2f), Is.False, "the ground has drained");
            Assert.That(LandslideTriggers.Watch(true, 1.08f, 20f), Is.False);
        }

        [Test]
        public void AZonesOutlineHasNoLinesInsideIt()
        {
            // A path that wanders back over itself.
            var circles = new List<(float x, float z, float r)> { (0f, 0f, 100f), (250f, 0f, 120f), (300f, 200f, 100f), (100f, 150f, 150f), (120f, -200f, 100f) };
            List<(float ax, float az, float bx, float bz)> pieces = ZoneOutline.Of(circles);
            Assert.That(pieces, Is.Not.Empty);
            foreach ((float ax, float az, float bx, float bz) in pieces)
            {
                Assert.That(ZoneOutline.Inside(circles, (ax + bx) / 2, (az + bz) / 2, 1), Is.False);
                Assert.That(Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)), Is.LessThan(40));
            }

            Assert.That(ZoneOutline.Of(new List<(float x, float z, float r)> { (0f, 0f, 100f) }).Count, Is.EqualTo(24));
        }
    }
}
