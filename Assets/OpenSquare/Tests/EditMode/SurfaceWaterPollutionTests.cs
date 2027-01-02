using System;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>Sewage carried down rivers and spreading in lakes (issue #114).</summary>
    public class SurfaceWaterPollutionTests
    {
        // A 4 km square map with 8 m cells. A river 40 m wide runs along z = 1000 from west to east, falling 1 m per km;
        // a round lake 300 m across sits at (3000, 3000).
        const float Side = 4000f, MapCell = 8f, RiverZ = 1000f;

        static float River(float x, float z) => Math.Abs(z - RiverZ) <= 20f ? 20f - x * 0.001f : float.NaN;

        static float Lake(float x, float z)
        {
            float dx = x - 3000f, dz = z - 3000f;
            return dx * dx + dz * dz <= 300f * 300f ? 5f : float.NaN;
        }

        static float Both(float x, float z)
        {
            float r = River(x, z);
            return float.IsNaN(r) ? Lake(x, z) : r;
        }

        static SurfaceWaterPollution Model(Func<float, float, float> water = null) =>
            new SurfaceWaterPollution(SurfaceWaterPollution.LayerOf(new NumberLayerSet(0f, 0f, Side, Side, MapCell)), water ?? Both);

        static void Run(SurfaceWaterPollution m, int hours, params WaterSpill[] spills)
        {
            for (int n = 0; n < hours * 6; n++) m.Step(600, spills);
        }

        static float At(SurfaceWaterPollution m, float x, float z)
        {
            m.Layer.CellOf(x, z, out int i, out int j);
            return m.Layer.Get(i, j);
        }

        // 50 L/s of raw sewage from a works on the river's north bank at x = 1000.
        static readonly WaterSpill Works = new WaterSpill(1000f, RiverZ + 40f, 50_000);

        [Test]
        public void LayerIsSavedOnThirtyTwoMetreCells()
        {
            SurfaceWaterPollution m = Model();
            Assert.That(m.Layer.Kind, Is.EqualTo(NumberLayerKind.Saved));
            Assert.That(m.Layer.CellSize, Is.EqualTo(32f));
            Assert.That(m.Layer.Name, Is.EqualTo(SurfaceWaterPollution.LayerName));
        }

        [Test]
        public void SewageIsCarriedDownstreamNotUp()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 24, Works);

            float upstream = At(m, 700f, RiverZ), outfall = m.ConcentrationNear(Works.X, Works.Z);
            float below = At(m, 1500f, RiverZ), farBelow = At(m, 2500f, RiverZ);
            Assert.That(outfall, Is.GreaterThan(1000f), "a few thousand ppm at the outfall");
            Assert.That(below, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm), "dirty half a kilometre downstream");
            Assert.That(farBelow, Is.LessThan(below), "fading further down");
            Assert.That(farBelow, Is.GreaterThan(0f));
            Assert.That(upstream, Is.LessThan(below / 10f), "very little gets upstream");
        }

        [Test]
        public void OutfallSettlesNearTheSpillOverTheReferenceFlow()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 48, Works);
            float expected = Works.MlPerS / SurfaceWaterPollution.ReferenceFlowM3PerS; // 10 000 ppm, 1 %
            Assert.That(m.ConcentrationNear(Works.X, Works.Z), Is.InRange(expected / 3f, expected * 2f), "the cell the works spills into");
        }

        [Test]
        public void LandStaysClean()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 24, Works);
            Assert.That(At(m, 1000f, RiverZ + 200f), Is.EqualTo(0f));
            Assert.That(At(m, 1500f, RiverZ - 100f), Is.EqualTo(0f));
        }

        [Test]
        public void SpillFarFromWaterGoesNowhere()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 2, new WaterSpill(2000f, 2000f, 50_000));
            Assert.That(m.Layer.IsEmpty);
        }

        [Test]
        public void LakeSpreadsEvenly()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 24, new WaterSpill(3000f, 3000f, 20_000));
            float centre = At(m, 3000f, 3000f);
            float east = At(m, 3128f, 3000f), west = At(m, 2872f, 3000f), north = At(m, 3000f, 3128f);
            Assert.That(centre, Is.GreaterThan(east));
            Assert.That(east, Is.GreaterThan(0f));
            Assert.That(west, Is.EqualTo(east).Within(east * 0.01f), "still water spreads alike every way");
            Assert.That(north, Is.EqualTo(east).Within(east * 0.01f));
            Assert.That(At(m, 3000f, 3500f), Is.EqualTo(0f), "beyond the shore is land");
        }

        [Test]
        public void CleansUpOnceTheSpillStops()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 24, Works);
            float before = At(m, 1500f, RiverZ);
            Run(m, 24);
            Assert.That(At(m, 1500f, RiverZ), Is.LessThan(before / 20f));
            Run(m, 24 * 10);
            Assert.That(m.Layer.IsEmpty, "back to clean water in days");
        }

        [Test]
        public void SameSpillsGiveTheSameBits()
        {
            byte[] Once()
            {
                SurfaceWaterPollution m = Model();
                Run(m, 12, Works, new WaterSpill(3000f, 3300f, 5_000));
                using var stream = new MemoryStream();
                using (var w = new BinaryWriter(stream)) m.Layer.Write(w);
                return stream.ToArray();
            }

            Assert.That(Once(), Is.EqualTo(Once()));
        }

        [Test]
        public void IntakesNearTheBankReadTheRiver()
        {
            SurfaceWaterPollution m = Model();
            Run(m, 24, Works);
            float bank = m.ConcentrationNear(1500f, RiverZ - 50f);
            Assert.That(bank, Is.EqualTo(At(m, 1500f, RiverZ)).Within(bank * 0.5f + 1f));
            Assert.That(m.ConcentrationNear(1500f, RiverZ + 500f), Is.EqualTo(0f), "no water within reach");
        }

        // ---- rivers that follow their line (#1814): 12 km of level water, 100 m wide with a line of 20 m

        const float Long = 12_000f, Bend = 6_000f;

        static float BendZ(float x) => 1500f + (x > Bend ? (x - Bend) * 0.25f : 0f);

        static float FlatRiver(float x, float z) => Math.Abs(z - BendZ(x)) <= 50f ? 3f : float.NaN;

        static OpenSquare.Core.Terrain.RiverFlow FlatFlow(float endX = Long)
        {
            var xs = new System.Collections.Generic.List<float>();
            var zs = new System.Collections.Generic.List<float>();
            for (float x = 0f; x <= endX; x += 200f)
            {
                xs.Add(x);
                zs.Add(BendZ(x));
            }

            var line = new OpenSquare.Core.Terrain.RiverLine(20f, xs.ToArray(), zs.ToArray());
            return new OpenSquare.Core.Terrain.RiverFlow(new[] { line }, 0f, 0f, Long, Side, -100f, (x, z) => 3f);
        }

        static SurfaceWaterPollution FlatModel(Func<float, float, float> water = null, Func<float, float, bool> still = null, float endX = Long) =>
            new SurfaceWaterPollution(SurfaceWaterPollution.LayerOf(new NumberLayerSet(0f, 0f, Long, Side, MapCell)), water ?? FlatRiver, new RiverCourse(FlatFlow(endX)), still);

        // 50 L/s of raw sewage from the north bank at x = 3000 into a river of 5 m³/s: 1 %, 10 000 ppm.
        static readonly WaterSpill FlatWorks = new WaterSpill(3000f, 1560f, 50_000, 5f);

        [Test]
        public void SewageGoesDownALevelRiverAndNeverUp()
        {
            SurfaceWaterPollution m = FlatModel();
            Run(m, 24, FlatWorks);
            foreach (float x in new[] { 2900f, 2700f, 2000f, 500f })
            {
                Assert.That(m.ConcentrationNear(x, 1500f), Is.LessThan(1f), "an intake " + (3000f - x) + " m above the outfall draws clean water");
            }

            Assert.That(m.ConcentrationNear(FlatWorks.X, FlatWorks.Z), Is.InRange(2_500f, 12_000f), "the outfall");
            float near = m.ConcentrationNear(4000f, 1500f), middle = m.ConcentrationNear(8000f, BendZ(8000f)), far = m.ConcentrationNear(11_500f, BendZ(11_500f));
            Assert.That(near, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm));
            Assert.That(middle, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm), "the towns further down notice, past the bend too");
            Assert.That(far, Is.GreaterThan(0f).And.LessThan(middle));
        }

        [Test]
        public void ARiverCarriesItsDirtAtItsOwnSpeed()
        {
            SurfaceWaterPollution m = FlatModel();
            Run(m, 1, FlatWorks);   // an hour at 1 m/s: 3.6 km
            Assert.That(m.ConcentrationNear(5000f, 1500f), Is.GreaterThan(100f), "2 km down within the hour");
            Assert.That(m.ConcentrationNear(9000f, BendZ(9000f)), Is.LessThan(100f), "not yet 6 km down");
            Run(m, 12);
            Assert.That(m.ConcentrationNear(5000f, 1500f), Is.LessThan(100f), "gone down the river, off the map");
            Run(m, 24 * 4);
            Assert.That(m.Layer.IsEmpty);
        }

        [Test]
        public void ARiverIntoTheSeaSpreadsThere()
        {
            // The river ends at x = 8000 in the sea.
            float Water(float x, float z) => x >= 8000f ? 3f : FlatRiver(x, z);
            SurfaceWaterPollution m = FlatModel(Water, null, 8000f);
            Run(m, 24, FlatWorks);
            float river = m.ConcentrationNear(7800f, BendZ(7800f)), mouth = m.ConcentrationNear(8100f, BendZ(8000f)), sea = m.ConcentrationNear(10_000f, BendZ(8000f));
            Assert.That(mouth, Is.GreaterThan(0f).And.LessThan(river * 2f), "it does not pile up at the mouth");
            Assert.That(sea, Is.LessThan(mouth / 10f), "still water keeps it near the mouth");
        }

        [Test]
        public void ALakeOverARiversLineStaysStill()
        {
            // A reservoir over the river from x = 2500 to 4500.
            SurfaceWaterPollution m = FlatModel(null, (x, z) => x > 2500f && x < 4500f);
            Run(m, 12, FlatWorks);
            float below = m.ConcentrationNear(3200f, 1500f), above = m.ConcentrationNear(2800f, 1500f);
            Assert.That(above, Is.GreaterThan(0f), "still water spreads both ways");
            Assert.That(above, Is.EqualTo(below).Within(below * 0.5f));
        }

        static float Most(SurfaceWaterPollution m, float fromX, float toX)
        {
            float most = 0f;
            foreach ((float x, float _, float ppm) in m.CellsAbove(0.001f))
            {
                if (x >= fromX && x <= toX) most = Math.Max(most, ppm);
            }

            return most;
        }

        [Test]
        public void DirtDoesNotPileUpWhereARiverRunsIntoAReservoir()
        {
            // The line runs on under a reservoir from x = 5000 to 7000, with kilometres of river below it.
            SurfaceWaterPollution m = FlatModel(null, (x, z) => x > 5000f && x < 7000f);
            Run(m, 48, FlatWorks);
            float outfall = Most(m, 2900f, 3300f), head = Most(m, 4800f, 5400f);
            Assert.That(head, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm), "it reaches the reservoir");
            Assert.That(head, Is.LessThan(outfall), "and is nowhere dirtier than at the outfall");
        }

        [TestCase(150f)]
        [TestCase(300f)]
        public void ARiverCarriesOnPastAGapInItsWater(float gap)
        {
            // Dry ground over the line, as a culvert or a wide bridge leaves it on the water grid.
            SurfaceWaterPollution m = FlatModel((x, z) => x > 5000f && x < 5000f + gap ? float.NaN : FlatRiver(x, z));
            Run(m, 48, FlatWorks);
            float outfall = Most(m, 2900f, 3300f), above = Most(m, 4600f, 5010f), below = Most(m, 5000f + gap, 6000f);
            Assert.That(above, Is.LessThan(outfall * 1.5f), "it does not pile up at the gap");
            Assert.That(below, Is.GreaterThan(outfall * 0.3f), "and goes on below it");
        }

        [TestCase(0f)]
        [TestCase(100f)]
        [Category(TestCategories.Slow)]
        public void ARiverOutOfADirtyReservoirIsAsDirty(float dam)
        {
            // A reservoir over the river from x = 2500 to 4500, the works by it, and a dam (dry cells) at its end.
            SurfaceWaterPollution m = FlatModel((x, z) => x > 4500f && x < 4500f + dam ? float.NaN : FlatRiver(x, z), (x, z) => x > 2500f && x <= 4500f);
            Run(m, 72, new WaterSpill(4300f, 1560f, 50_000, 5f));
            float lake = m.ConcentrationNear(4470f, 1500f), river = m.ConcentrationNear(4600f + dam, 1500f);
            Assert.That(lake, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm));
            Assert.That(river, Is.InRange(lake * 0.5f, lake * 1.5f), "the river below is the reservoir's water");
            Assert.That(m.ConcentrationNear(7000f, BendZ(7000f)), Is.GreaterThan(lake * 0.3f), "and carries it on");
            Assert.That(m.ConcentrationNear(2000f, 1500f), Is.LessThan(1f), "none goes up the river above it");
        }

        [Test]
        public void ARiverThatStartsFromADirtyStreamIsAsDirty()
        {
            // The line starts at x = 4000; above it the same water falls 1 m a km without a line.
            float Water(float x, float z) => float.IsNaN(FlatRiver(x, z)) ? float.NaN : x < 4000f ? 7f - x * 0.001f : 2.9f;
            var line = new OpenSquare.Core.Terrain.RiverLine(20f, new[] { 4000f, Bend, Long }, new[] { BendZ(4000f), BendZ(Bend), BendZ(Long) });
            var flow = new OpenSquare.Core.Terrain.RiverFlow(new[] { line }, 0f, 0f, Long, Side, -100f, (x, z) => 3f);
            var m = new SurfaceWaterPollution(SurfaceWaterPollution.LayerOf(new NumberLayerSet(0f, 0f, Long, Side, MapCell)), Water, new RiverCourse(flow));
            Run(m, 48, new WaterSpill(3000f, 1560f, 50_000, 5f));
            float stream = m.ConcentrationNear(3500f, 1500f), river = m.ConcentrationNear(4300f, 1500f);
            Assert.That(stream, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm));
            Assert.That(river, Is.InRange(stream * 0.4f, stream * 1.5f));
        }

        [Test]
        public void ATributarysDirtMixesIntoItsRiver()
        {
            // A river of 100 m along z = 1000 and a stream of 40 m from the north into it at x = 6000, all level.
            float Water(float x, float z) => Math.Abs(z - 1000f) <= 50f || (Math.Abs(x - 6000f) <= 20f && z >= 1000f && z <= 3800f) ? 3f : float.NaN;
            var lines = new[]
            {
                new OpenSquare.Core.Terrain.RiverLine(100f, new[] { 0f, 6000f, Long }, new[] { 1000f, 1000f, 1000f }),
                new OpenSquare.Core.Terrain.RiverLine(8f, new[] { 6000f, 6000f }, new[] { 3800f, 1000f }),
            };
            var flow = new OpenSquare.Core.Terrain.RiverFlow(lines, 0f, 0f, Long, Side, -100f, (x, z) => 3f);
            flow.WarmStart(1000);
            int above = flow.ReachAt(6000f, 1300f, 100f), below = flow.ReachAt(6600f, 1000f, 100f);
            var course = new RiverCourse(flow);
            float mix = course.MixInto(above, below);
            Assert.That(mix, Is.GreaterThan(0f).And.LessThan(0.1f), "the river is far bigger than the stream");
            Assert.That(course.MixInto(below, above), Is.EqualTo(1f));

            var m = new SurfaceWaterPollution(SurfaceWaterPollution.LayerOf(new NumberLayerSet(0f, 0f, Long, Side, MapCell)), Water, course);
            Run(m, 48, new WaterSpill(6000f, 3000f, 50_000, 5f));
            float stream = Most(m, 5900f, 6100f), river = Most(m, 6200f, 6800f);
            Assert.That(stream, Is.GreaterThan(SurfaceWaterPollution.BathingLimitPpm));
            Assert.That(river, Is.GreaterThan(0f).And.LessThan(stream * mix * 1.5f), "the river's own water thins it");
        }

        [Test]
        public void EffectsFollowTheThresholds()
        {
            Assert.That(SurfaceWaterPollution.ExtraTreatmentPermille(50f), Is.EqualTo(0));
            Assert.That(SurfaceWaterPollution.ExtraTreatmentPermille(SurfaceWaterPollution.HeavyTreatmentPpm), Is.EqualTo(1000));
            Assert.That(SurfaceWaterPollution.ExtraTreatmentPermille(1e6f), Is.EqualTo(2000));

            Assert.That(SurfaceWaterPollution.IntakeOutputPermille(1000f), Is.EqualTo(1000));
            Assert.That(SurfaceWaterPollution.IntakeOutputPermille(11_000f), Is.EqualTo(500));
            Assert.That(SurfaceWaterPollution.IntakeOutputPermille(SurfaceWaterPollution.IntakeClosePpm), Is.EqualTo(0));

            Assert.That(SurfaceWaterPollution.ShoreNuisancePermille(99f), Is.EqualTo(0));
            Assert.That(SurfaceWaterPollution.ShoreNuisancePermille(100f), Is.EqualTo(50));
            Assert.That(SurfaceWaterPollution.ShoreNuisancePermille(1e5f), Is.EqualTo(1000));
        }

        [Test]
        public void SurfaceIntakesAreTheOnesOnWater()
        {
            Assert.That(SurfaceWaterPollution.IsSurfaceIntake(UtilityCatalog.Facility("water.river_intake")));
            Assert.That(SurfaceWaterPollution.IsSurfaceIntake(UtilityCatalog.Facility("water.lake_intake")));
            Assert.That(SurfaceWaterPollution.IsSurfaceIntake(UtilityCatalog.Facility("water.desalination")));
            Assert.That(SurfaceWaterPollution.IsSurfaceIntake(UtilityCatalog.Facility("water.well")), Is.False);
            Assert.That(SurfaceWaterPollution.IsSurfaceIntake(UtilityCatalog.Facility("water.treatment_works")), Is.False);
        }
    }
}
