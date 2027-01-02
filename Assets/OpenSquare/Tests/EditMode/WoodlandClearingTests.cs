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
            double timber = 0;
            foreach (WoodlandClearing.Cell c in WoodlandClearing.Find(forest, area, out _))
            {
                forest.TryGet(c.I, c.J, out Stand s);
                timber += s.CubicMetres * ForestStands.TonnesPerCubicMetre;
            }

            Assert.That(WoodlandClearing.Clear(forest, area, out double tonnes), Is.EqualTo(16));
            Assert.That(tonnes, Is.EqualTo(timber).Within(1e-3));
            Assert.That(forest.Revision, Is.GreaterThan(before), "the canopy is worked out again");
            Assert.That(forest.FelledTonnes, Is.EqualTo(timber).Within(1e-3), "felled for the city to sell (#1823)");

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

        [Test]
        public void TheFeeIsThePerHectareFeeTimesTheHectaresCleared()
        {
            Assert.That(WoodlandClearing.FeeCents(0, 300_000), Is.EqualTo(0));
            Assert.That(WoodlandClearing.FeeCents(10, 0), Is.EqualTo(0), "a ruleset may charge nothing");
            // A stand of 64 m is 0.4096 ha: ten of them, 4.096 ha, at 3000 euros a hectare.
            Assert.That(WoodlandClearing.FeeCents(10, 300_000), Is.EqualTo(1_228_800));
            ForestStands forest = Seeded();
            AreaSelection area = AreaSelection.Drag(0f, 0f, 256f, 256f);
            Assert.That(WoodlandClearing.FeeCents(forest, area, 300_000), Is.EqualTo(WoodlandClearing.FeeCents(16, 300_000)));
            Assert.That(RoadCostRules.Default().WoodlandReplantingCentsPerHa, Is.GreaterThan(0), "the default rules charge a fee");
        }

        [Test]
        public void TheWellbeingCostFadesAsTheWoodsRegrow()
        {
            ForestStands forest = Seeded();
            Assert.That(WoodlandClearing.QualityPenalty(forest, 130f, 130f, 4), Is.EqualTo(0), "nothing cleared yet");
            WoodlandClearing.Clear(forest, AreaSelection.Drag(0f, 0f, 256f, 256f));
            Assert.That(forest.ScarCount, Is.EqualTo(16));

            int beside = WoodlandClearing.QualityPenalty(forest, 130f, 130f, 4);
            Assert.That(beside, Is.EqualTo(4), "bare woods all round cost the most");
            Assert.That(WoodlandClearing.QualityPenalty(forest, 400f, 130f, 4), Is.LessThan(beside), "a home further off loses less");
            Assert.That(WoodlandClearing.QualityPenalty(forest, 900f, 900f, 4), Is.EqualTo(0), "far away, nothing");
            Assert.That(WoodlandClearing.QualityPenalty(forest, 130f, 130f, 0), Is.EqualTo(0), "a ruleset may turn it off");

            double bare = forest.RegrowingNear(130f, 130f, WoodlandClearing.WellbeingReachMetres);
            forest.Grow(7.5);   // half the years a broadleaf canopy takes to close (and pines close sooner)
            Assert.That(forest.RegrowingNear(130f, 130f, WoodlandClearing.WellbeingReachMetres), Is.LessThan(bare), "the bare ground is less so");
            forest.Grow(30);
            Assert.That(forest.ScarCount, Is.EqualTo(0), "closed again: forgotten");
            Assert.That(WoodlandClearing.QualityPenalty(forest, 130f, 130f, 4), Is.EqualTo(0));
        }

        [Test]
        public void TheRegrowingStandsAreSavedAndAnOldSaveHasNone()
        {
            ForestStands forest = Seeded();
            WoodlandClearing.Clear(forest, AreaSelection.Drag(0f, 0f, 128f, 128f));
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms, System.Text.Encoding.UTF8, true)) forest.Write(w);
            ms.Position = 0;
            ForestStands back;
            using (var r = new System.IO.BinaryReader(ms, System.Text.Encoding.UTF8, true)) back = ForestStands.Read(r);
            Assert.That(back.ScarCount, Is.EqualTo(4));
            Assert.That(WoodlandClearing.QualityPenalty(back, 60f, 60f, 4), Is.EqualTo(WoodlandClearing.QualityPenalty(forest, 60f, 60f, 4)));

            // A format 1 save ends after the stands: the same bytes without the scars read with none.
            byte[] bytes = ms.ToArray();
            const int BuiltOver = 4 + 4 + 4 + 1 + 8; // format 3's tail, with nothing built over
            byte[] old = new byte[bytes.Length - BuiltOver - 4 - 4 * 4];
            System.Array.Copy(bytes, old, old.Length);
            old[0] = 1;
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(old))) back = ForestStands.Read(r);
            Assert.That(back.ScarCount, Is.EqualTo(0));
        }
    }
}
