using NUnit.Framework;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>Natural woodland cleared by an area bulldoze with a state permit (M13 wave 2).</summary>
    public class WoodlandClearingTests
    {
        const byte Residential = 1, Natural = 6, Protected = 7;

        // A 1024 m square map: natural land west of x = 512, protected north-east, homes south-east (as ForestryTests).
        static byte Plan(float x, float z) => x < 512f ? Natural : z >= 512f ? Protected : Residential;

        static ForestStands Seeded()
        {
            var s = new ForestStands(0f, 0f, 1024f, 1024f);
            s.Sync(Plan, null, null);
            return s;
        }

        [Test]
        public void TheStandsWithTheirCentreInsideAreFoundAndNoOthers()
        {
            ForestStands forest = Seeded();
            System.Collections.Generic.List<WoodlandClearing.Cell> cells = WoodlandClearing.Find(forest, AreaSelection.Drag(0f, 0f, 256f, 256f), out int reserve);
            Assert.That(cells.Count, Is.EqualTo(16), "4 by 4 stands of 64 m");
            Assert.That(reserve, Is.EqualTo(0));
            foreach (WoodlandClearing.Cell c in cells)
            {
                Assert.That(c.X, Is.InRange(0f, 256f));
                Assert.That(c.Z, Is.InRange(0f, 256f));
            }

            Assert.That(WoodlandClearing.Find(forest, AreaSelection.Drag(40f, 40f, 60f, 60f), out _), Is.Empty, "no centre inside a corner of a stand");
            Assert.That(WoodlandClearing.Find(null, AreaSelection.Drag(0f, 0f, 256f, 256f), out _), Is.Empty);
        }

        [Test]
        public void ProtectedWoodsAreCountedAndStay()
        {
            ForestStands forest = Seeded();
            AreaSelection reserve = AreaSelection.Drag(512f, 512f, 768f, 768f);
            Assert.That(WoodlandClearing.Find(forest, reserve, out int stays), Is.Empty);
            Assert.That(stays, Is.EqualTo(16));
            Assert.That(WoodlandClearing.Clear(forest, reserve), Is.EqualTo(0));
            forest.TryGet(8, 8, out Stand stand);
            Assert.That(stand.VolumePerHa, Is.GreaterThan(0f), "the reserve keeps its trees");
        }

        [Test]
        public void ClearingTakesTheTimberAndOnlyInsideAndOnlyOnce()
        {
            ForestStands forest = Seeded();
            uint before = forest.Revision;
            AreaSelection area = AreaSelection.Drag(0f, 0f, 256f, 256f);
            Assert.That(WoodlandClearing.Clear(forest, area), Is.EqualTo(16));
            Assert.That(forest.Revision, Is.GreaterThan(before), "the canopy is worked out again");
            Assert.That(forest.FelledTonnes, Is.EqualTo(0.0), "lost, not logs");

            forest.TryGet(0, 0, out Stand inside);
            Assert.That(inside.VolumePerHa, Is.EqualTo(0f));
            Assert.That(inside.AgeYears, Is.EqualTo(0f), "it starts again from bare ground");
            forest.TryGet(4, 0, out Stand outside);
            Assert.That(outside.VolumePerHa, Is.GreaterThan(0f), "the next stand east is untouched");

            Assert.That(WoodlandClearing.Clear(forest, area), Is.EqualTo(0), "nothing left to clear");
            Assert.That(WoodlandClearing.Find(forest, area, out _), Is.Empty);
        }

        [Test]
        public void ARotatedRectangleClearsOnlyWhatItCovers()
        {
            ForestStands forest = Seeded();
            AreaSelection turned = AreaSelection.Drag(256f, 64f, 256f + 200f, 64f + 200f, 45f);
            int count = WoodlandClearing.Find(forest, turned, out _).Count;
            int box = WoodlandClearing.Find(forest, AreaSelection.Drag(turned.MinX, turned.MinZ, turned.MaxX, turned.MaxZ), out _).Count;
            Assert.That(count, Is.GreaterThan(0));
            Assert.That(count, Is.LessThan(box), "the box round a turned rectangle holds more stands than it does");
        }

        [Test]
        public void TheWoodlandFilterIsItsOwnAndInAll()
        {
            Assert.That(DemolitionFilter.Woodland & DemolitionFilter.All, Is.EqualTo(DemolitionFilter.Woodland));
            Assert.That((int)DemolitionFilter.Woodland & ((int)DemolitionFilter.Roads | (int)DemolitionFilter.Buildings | (int)DemolitionFilter.Props
                | (int)DemolitionFilter.Trees | (int)DemolitionFilter.Underground | (int)DemolitionFilter.Utilities | (int)DemolitionFilter.Transport
                | (int)DemolitionFilter.Waterworks), Is.EqualTo(0));
        }
    }
}
