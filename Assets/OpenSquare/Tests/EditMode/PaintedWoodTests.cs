using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Forestry;

namespace OpenSquare.Tests
{
    /// <summary>Woods painted with the forest brush become forest stands that forestry works (issue #698). Pure: runs in .NET too.</summary>
    public class PaintedWoodTests
    {
        const byte Residential = 1, Natural = ForestStands.LandNatural;

        static List<(float x, float z)> Trees(float cx, float cz, int count)
        {
            var list = new List<(float x, float z)>();
            for (int i = 0; i < count; i++) list.Add((cx - 30f + (i % 10) * 6f, cz - 30f + (i / 10) * 6f));
            return list;
        }

        [Test]
        public void AStandWithEnoughHandPlacedTreesIsAPaintedWood()
        {
            var s = new ForestStands(0f, 0f, 1024f, 1024f);
            Assert.That(ForestStands.PaintedWoodTrees, Is.EqualTo(41), "100 trees a hectare on a 64 m stand");
            HashSet<int> woods = s.PaintedWoods(Trees(32f, 32f, 41));
            Assert.That(woods, Is.EquivalentTo(new[] { 0 }));
            Assert.That(s.PaintedWoods(Trees(32f, 32f, 40)), Is.Empty, "a few trees in a park are not a wood");
            Assert.That(s.PaintedWoods(new[] { (-5f, 3f), (float.NaN, 1f) }), Is.Empty, "off the grid");
            Assert.That(s.IndexAt(70f, 1f), Is.EqualTo(1));
            Assert.That(s.IndexAt(1f, 70f), Is.EqualTo(s.CellsX));
        }

        [Test]
        public void APaintedWoodOnTownLandIsManagedAndGoesWhenThinnedOut()
        {
            var s = new ForestStands(0f, 0f, 1024f, 1024f);
            s.Sync((x, z) => Residential, null, null);
            Assert.That(s.Count, Is.EqualTo(0));
            s.Sync((x, z) => Residential, null, null, s.PaintedWoods(Trees(32f, 32f, 60)));
            Assert.That(s.TryGet(0, 0, out Stand wood), Is.True);
            Assert.That(wood.Use, Is.EqualTo(StandUse.Managed), "forestry may fell it once mature");
            Assert.That(wood.AgeYears, Is.EqualTo(0f), "planted now");
            Assert.That(s.Count, Is.EqualTo(1));
            s.Grow(TreeKinds.RotationYears(wood.Kind) + 1);
            Assert.That(s.MatureTonnes(32f, 32f, 10f), Is.GreaterThan(0), "harvestable when grown");
            s.Sync((x, z) => Residential, null, null, s.PaintedWoods(Trees(32f, 32f, 10)));
            Assert.That(s.Count, Is.EqualTo(0), "thinned below a wood, the stand goes");
        }

        [Test]
        public void APaintedWoodOnNaturalLandIsTheStandAlreadyThere()
        {
            var s = new ForestStands(0f, 0f, 256f, 256f);
            s.Sync((x, z) => Natural, null, null);
            s.TryGet(0, 0, out Stand before);
            s.Sync((x, z) => Natural, null, null, s.PaintedWoods(Trees(32f, 32f, 60)));
            s.TryGet(0, 0, out Stand after);
            Assert.That(after.AgeYears, Is.EqualTo(before.AgeYears));
            Assert.That(after.Use, Is.EqualTo(StandUse.Managed));
        }
    }
}
