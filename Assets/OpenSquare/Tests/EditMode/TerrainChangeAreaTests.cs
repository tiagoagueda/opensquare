using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The map keeps the area of each ground change and notes where a view read the ground
    /// (issue #1028), so a view builds again only when the ground moved where it read it.
    /// </summary>
    public class TerrainChangeAreaTests
    {
        static TerrainMap Flat() => new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(10f));

        static void Raise(TerrainMap map, float x, float z) => Terraformer.Apply(map,
            new TerraformBrush { Centre = new float2(x, z), Radius = 20f, Strength = 2f, Operation = TerraformOperation.Raise },
            TerraformContext.ScenarioEditor);

        [Test]
        public void EachCommitRecordsItsAreaGrownByACell()
        {
            TerrainMap map = Flat();
            Raise(map, 300f, 300f);
            var areas = new List<ChangedArea>();
            Assert.That(map.Changes.Since(0, map.DeltaRevision, areas), Is.True);
            Assert.That(areas.Count, Is.EqualTo(1));
            Assert.That(areas[0].MinX, Is.LessThanOrEqualTo(300f - 20f - 8f + 0.01f));
            Assert.That(areas[0].MaxZ, Is.GreaterThanOrEqualTo(300f + 20f + 8f - 0.01f));
            Assert.That(areas[0].Meets(600f, 600f, 700f, 700f), Is.False);
        }

        [Test]
        public void ReadsAreNotedOnlyWhileReading()
        {
            TerrainMap map = Flat();
            var footprint = new GroundFootprint();
            map.HeightAt(new float2(900f, 900f));
            GroundFootprint before = map.BeginReading(footprint);
            map.HeightAt(new float2(100f, 100f));
            map.CoarseHeightAt(new float2(500f, 100f));
            map.EndReading(before);
            map.HeightAt(new float2(1500f, 1500f));
            Assert.That(footprint.CellCount, Is.EqualTo(2));
            Assert.That(footprint.Meets(new List<ChangedArea> { new ChangedArea(90f, 90f, 110f, 110f) }), Is.True);
            Assert.That(footprint.Meets(new List<ChangedArea> { new ChangedArea(1490f, 1490f, 1510f, 1510f) }), Is.False);
        }

        [Test]
        public void AViewIgnoresGroundMovedElsewhereAndRebuildsForItsOwn()
        {
            TerrainMap map = Flat();
            var watch = new GroundWatch();
            watch.Building(map, map.DeltaRevision);
            GroundFootprint before = map.BeginReading(watch.Footprint);
            map.HeightAt(new float2(300f, 300f)); // a lamp standing here
            map.EndReading(before);

            Raise(map, 1500f, 1500f);
            Assert.That(watch.Moved(map, map.DeltaRevision, map.Changes), Is.False, "a pad graded far away");
            Raise(map, 310f, 300f);
            Assert.That(watch.Moved(map, map.DeltaRevision, map.Changes), Is.True, "the ground under the lamp");
        }
    }
}
