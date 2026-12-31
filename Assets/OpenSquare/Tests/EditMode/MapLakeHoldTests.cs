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

        [Test]
        public void TheLandslideWatchNeedsRainInTheGround()
        {
            Assert.That(LandslideTriggers.Watch(false, 1.01f, 0f), Is.False, "a steep dry slope");
            Assert.That(LandslideTriggers.Watch(false, 1.01f, 20f), Is.True);
            Assert.That(LandslideTriggers.Watch(true, 1.05f, 20f), Is.True);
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
