using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Fishing;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>The Food and timber map mode (issue #681): the field under a point, the class of each field, stand and ground, and the painted layer. Plain C#.</summary>
    public class HarvestLensTests
    {
        static FarmFields Fields(float forwardX, float forwardZ)
        {
            var plans = new List<FieldPlan>();
            // The farmstead stands 70 m towards the street from the plot's centre, leaving room for fields behind it.
            FarmFields.Plan(7, 500f, 700f, forwardX, forwardZ, 50f, 100f, 500f + forwardX * 70f, 700f + forwardZ * 70f, 10f, FarmRole.Arable, 0f, plans);
            var fields = new FarmFields();
            fields.Sync(plans, ClimateCatalog.Lisbon, _ => SoilFertility.Prime, 0);
            return fields;
        }

        // ---------------------------------------------------------------- the field under a point

        [TestCase(0f, 1f)]
        [TestCase(1f, 0f)]
        [TestCase(0.6f, 0.8f)]
        [TestCase(-0.8f, 0.6f)]
        public void AFieldIsFoundInsideItsOrientedRectangleAndNotOutside(float forwardX, float forwardZ)
        {
            FarmFields fields = Fields(forwardX, forwardZ);
            Assert.That(fields.Count, Is.GreaterThan(0));
            foreach (FarmField f in fields.Fields)
            {
                float fl = (float)System.Math.Sqrt(f.ForwardX * f.ForwardX + f.ForwardZ * f.ForwardZ);
                float fx = f.ForwardX / fl, fz = f.ForwardZ / fl;
                float rx = fz, rz = -fx;
                Assert.That(fields.TryGetAt(f.X, f.Z, out FarmField centre), Is.True);
                Assert.That(centre.Id, Is.EqualTo(f.Id));
                foreach ((float a, float b) in new[] { (0.9f, 0.9f), (-0.9f, 0.9f), (0.9f, -0.9f), (-0.9f, -0.9f) })
                {
                    float x = f.X + fx * f.HalfDepth * a + rx * f.HalfWidth * b, z = f.Z + fz * f.HalfDepth * a + rz * f.HalfWidth * b;
                    Assert.That(fields.TryGetAt(x, z, out FarmField corner), Is.True, $"({a}, {b})");
                    Assert.That(corner.Id, Is.EqualTo(f.Id));
                }

                // Past the back of the field, and past its side beyond the track to the next: nothing, even inside its bounding box.
                Assert.That(fields.TryGetAt(f.X - fx * (f.HalfDepth + 1f), f.Z - fz * (f.HalfDepth + 1f), out _), Is.False);
            }

            Assert.That(fields.TryGetAt(-5000f, -5000f, out _), Is.False);
        }

        // ---------------------------------------------------------------- classes

        [Test]
        public void FieldsAreClassedByStageWaterAndAPoorHarvest()
        {
            var f = new FarmField { Crop = CropKind.WinterWheat, Stage = FieldStage.Bare };
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.Bare));
            f.Stage = FieldStage.Sown;
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.Sown));
            f.Stage = FieldStage.Growing;
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.Growing));
            f.Stage = FieldStage.Ripe;
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.Ripe));
            f.Irrigated = true;
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.RipeWatered));
            f.Stage = FieldStage.Growing;
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.GrowingWatered));

            f.Harvests = 1;
            f.LastYieldPermille = 300;
            Assert.That(HarvestLens.ClassOf(f), Is.EqualTo(HarvestLens.FieldClass.Poor), "a hit harvest shows whatever the stage");
            Assert.That(HarvestLens.IsPoor(f), Is.True);
            f.LastYieldPermille = 900;
            Assert.That(HarvestLens.IsPoor(f), Is.False);

            // A clover year is not a cash crop: its yield says nothing about a drought.
            var clover = new FarmField { Crop = CropKind.Clover, Stage = FieldStage.Growing, Harvests = 2, LastYieldPermille = 0 };
            Assert.That(HarvestLens.IsPoor(clover), Is.False);
        }

        [Test]
        public void WoodsAreClassedByUseAgeAndTimber()
        {
            Assert.That(HarvestLens.ClassOf(default(Stand)), Is.EqualTo(HarvestLens.WoodClass.None));
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Managed, TreeKind.Conifer, 5f, 20f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Young));
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Planned, TreeKind.Conifer, 90f, 400f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Growing), "no yard fells it");
            var whole = new Stand(StandUse.Managed, TreeKind.Conifer, 90f, 400f, 1f);
            var half = new Stand(StandUse.Managed, TreeKind.Conifer, 90f, 400f, 1f, 0.5f);
            Assert.That(HarvestLens.StandTonnes(half), Is.EqualTo(HarvestLens.StandTonnes(whole) / 2).Within(1e-3), "half built over");
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Managed, TreeKind.Conifer, 30f, 200f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Growing));
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Managed, TreeKind.Conifer, 50f, 400f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Ready));
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Managed, TreeKind.Broadleaf, 50f, 300f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Growing), "broadleaves are felled at 80");
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Reserve, TreeKind.Conifer, 90f, 500f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Reserve));
            Assert.That(HarvestLens.ClassOf(new Stand(StandUse.Managed, TreeKind.Conifer, 0f, 0f, 1f)), Is.EqualTo(HarvestLens.WoodClass.Cleared), "burnt to the last tree");
            Assert.That(HarvestLens.RotationShare(new Stand(StandUse.Managed, TreeKind.Conifer, 22.5f, 100f, 1f)), Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void GroundsAreClassedByTheirStockAgainstCapacity()
        {
            Ground At(float stock, bool reserve = false, GroundKind kind = GroundKind.Coastal) => new Ground(kind, reserve, 1f, 10f, 100f, stock);
            Assert.That(HarvestLens.ClassOf(At(100f)), Is.EqualTo(HarvestLens.FishClass.Healthy));
            Assert.That(HarvestLens.ClassOf(At(60f)), Is.EqualTo(HarvestLens.FishClass.Healthy));
            Assert.That(HarvestLens.ClassOf(At(59f)), Is.EqualTo(HarvestLens.FishClass.FishedHard));
            Assert.That(HarvestLens.ClassOf(At(30f)), Is.EqualTo(HarvestLens.FishClass.FishedHard));
            Assert.That(HarvestLens.ClassOf(At(29f)), Is.EqualTo(HarvestLens.FishClass.Collapsing));
            Assert.That(HarvestLens.ClassOf(At(5f, reserve: true)), Is.EqualTo(HarvestLens.FishClass.Reserve), "a reserve is shown as one, whatever its stock");
            Assert.That(HarvestLens.ClassOf(At(50f, kind: GroundKind.None)), Is.EqualTo(HarvestLens.FishClass.None));
            Assert.That(HarvestLens.StockShare(new Ground(GroundKind.Inland, false, 1f, 1f, 0f, 0f)), Is.EqualTo(0f), "no capacity: no division by zero");
            Assert.That(HarvestLens.CollapsingShare, Is.GreaterThan((float)FishingGrounds.ClosedShare), "collapsing shows before the fleets stop");
        }

        // ---------------------------------------------------------------- the painted layer

        static NumberLayer Layer() => new NumberLayer("harvest", NumberLayerKind.Derived, 0f, 0f, 1024f, 1024f, 4f, 2, 0f, 0f, 100_000f, 1e-3f);

        static float ValueAt(NumberLayer layer, float x, float z)
        {
            layer.CellOf(x, z, out int i, out int j);
            return layer.Get(i, j);
        }

        [Test]
        public void TheFieldsViewPaintsEachFieldInItsClassAndNothingElsewhere()
        {
            FarmFields fields = Fields(0f, 1f);
            NumberLayer layer = Layer();
            Assert.That(layer.CellSize, Is.EqualTo(HarvestLens.CellMetres));
            HarvestLens.PaintFields(fields, layer);
            foreach (FarmField f in fields.Fields)
            {
                Assert.That(ValueAt(layer, f.X, f.Z), Is.EqualTo((float)HarvestLens.ClassOf(f)), "the field's centre");
            }

            Assert.That(ValueAt(layer, 50f, 50f), Is.EqualTo(0f), "ground with no field shows through");

            // Painted again after a field went: the old paint goes with it.
            HarvestLens.PaintFields(new FarmFields(), layer);
            Assert.That(layer.IsEmpty, Is.True);
            HarvestLens.PaintFields(null, layer);
            Assert.That(layer.IsEmpty, Is.True);
        }

        [Test]
        public void TheWoodsViewPaintsEachStandAndTheFishViewEachGround()
        {
            var stands = new ForestStands(0f, 0f, 1024f, 1024f);
            stands.Sync((x, z) => x < 512f ? (byte)6 : (byte)7, null, null);
            NumberLayer layer = Layer();
            HarvestLens.PaintWoods(stands, layer);
            Assert.That(ValueAt(layer, 96f, 96f), Is.EqualTo((float)HarvestLens.ClassOf(StandAt(stands, 96f, 96f))));
            Assert.That(StandAt(stands, 800f, 800f).Use, Is.EqualTo(StandUse.Reserve), "the protected land is a reserve");
            Assert.That(ValueAt(layer, 800f, 800f), Is.EqualTo((float)HarvestLens.ClassOf(StandAt(stands, 800f, 800f))));

            var grounds = new FishingGrounds(0f, 0f, 1024f, 1024f);
            grounds.Sync((x, z) => x >= 512f ? new WaterSample(10f, true, z >= 768f) : default);
            HarvestLens.PaintFish(grounds, layer);
            Assert.That(ValueAt(layer, 200f, 200f), Is.EqualTo(0f), "dry land");
            Assert.That(ValueAt(layer, 700f, 200f), Is.EqualTo((float)HarvestLens.FishClass.Healthy));
            Assert.That(ValueAt(layer, 700f, 900f), Is.EqualTo((float)HarvestLens.FishClass.Reserve));
        }

        static Stand StandAt(ForestStands stands, float x, float z)
        {
            Assert.That(stands.TryGetAt(x, z, out Stand s), Is.True);
            return s;
        }

        // ---------------------------------------------------------------- colours

        [TestCase(HarvestView.Fields)]
        [TestCase(HarvestView.Woods)]
        [TestCase(HarvestView.Fish)]
        public void EachClassHasItsOwnFlatColourAndNothingIsDrawnForZero(HarvestView view)
        {
            NumberRamp ramp = HarvestLens.RampOf(view);
            var seen = new HashSet<int>();
            foreach ((int cls, int rgb) in HarvestLens.Colours(view))
            {
                Assert.That(ramp.Rgb(cls), Is.EqualTo(rgb), "class " + cls);
                Assert.That(ramp.Rgb(cls - 0.3f), Is.EqualTo(rgb), "flat near class " + cls);
                Assert.That(ramp.Rgb(cls + 0.3f), Is.EqualTo(rgb), "flat near class " + cls);
                Assert.That(seen.Add(rgb), Is.True, "two classes share a colour");
            }

            Assert.That(ramp.Colour(0f), Is.EqualTo(0u), "no class: the ground shows through");
        }

        [Test]
        public void EveryClassOfAViewHasAColour()
        {
            var fields = new HashSet<int>();
            foreach ((int cls, int _) in HarvestLens.Colours(HarvestView.Fields)) fields.Add(cls);
            foreach (HarvestLens.FieldClass c in System.Enum.GetValues(typeof(HarvestLens.FieldClass)))
            {
                if (c != HarvestLens.FieldClass.None) Assert.That(fields, Has.Member((int)c), c.ToString());
            }

            var woods = new HashSet<int>();
            foreach ((int cls, int _) in HarvestLens.Colours(HarvestView.Woods)) woods.Add(cls);
            foreach (HarvestLens.WoodClass c in System.Enum.GetValues(typeof(HarvestLens.WoodClass)))
            {
                if (c != HarvestLens.WoodClass.None) Assert.That(woods, Has.Member((int)c), c.ToString());
            }

            var fish = new HashSet<int>();
            foreach ((int cls, int _) in HarvestLens.Colours(HarvestView.Fish)) fish.Add(cls);
            foreach (HarvestLens.FishClass c in System.Enum.GetValues(typeof(HarvestLens.FishClass)))
            {
                if (c != HarvestLens.FishClass.None) Assert.That(fish, Has.Member((int)c), c.ToString());
            }
        }

        // ---------------------------------------------------------------- who works it

        [Test]
        public void AYardReachesAStandWithinItsReachAndAFleetAGroundWithinADaysSail()
        {
            float reach = ForestStands.Reach(900);
            Assert.That(HarvestLens.YardReaches(0f, 0f, 900, reach - 1f, 0f), Is.True);
            Assert.That(HarvestLens.YardReaches(0f, 0f, 900, reach + 1f, 0f), Is.False);
            Assert.That(HarvestLens.YardReaches(0f, 0f, 90_000, ForestStands.ReachMetres + 100f, 0f), Is.True, "a bigger yard reaches further");
            Assert.That(HarvestLens.FleetReaches(0f, 0f, FishingGrounds.ReachMetres - 1f, 0f), Is.True);
            Assert.That(HarvestLens.FleetReaches(0f, 0f, FishingGrounds.ReachMetres + 1f, 0f), Is.False);
        }
    }
}
