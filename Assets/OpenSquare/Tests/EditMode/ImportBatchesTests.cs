using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>The city import's batches of streets sized by the time each took (issue #1100).</summary>
    public class ImportBatchesTests
    {
        [Test]
        public void ABatchQuickerThanTheBudgetGrowsAndASlowerOneShrinks()
        {
            Assert.That(ImportBatches.Next(100, ImportBatches.Budget / 1.5), Is.EqualTo(150));
            Assert.That(ImportBatches.Next(100, ImportBatches.Budget * 1.25), Is.EqualTo(80));
            Assert.That(ImportBatches.Next(100, ImportBatches.Budget), Is.EqualTo(100));
        }

        [Test]
        public void ItChangesByAtMostTwiceFromOneBatchToTheNext()
        {
            Assert.That(ImportBatches.Next(100, 1e-9), Is.EqualTo(200));
            Assert.That(ImportBatches.Next(100, 1000), Is.EqualTo(50));
            Assert.That(ImportBatches.Next(100, double.PositiveInfinity), Is.EqualTo(50));
        }

        [Test]
        public void ItKeepsWithinItsBoundsAndKeepsTheSizeWhenNothingWasMeasured()
        {
            Assert.That(ImportBatches.Next(ImportBatches.Least, 10), Is.EqualTo(ImportBatches.Least));
            Assert.That(ImportBatches.Next(ImportBatches.Most, 1e-6), Is.EqualTo(ImportBatches.Most));
            Assert.That(ImportBatches.Next(500, 0), Is.EqualTo(500));
            Assert.That(ImportBatches.Next(500, -1), Is.EqualTo(500));
            Assert.That(ImportBatches.Next(500, double.NaN), Is.EqualTo(500));
            Assert.That(ImportBatches.Next(1, 0), Is.EqualTo(ImportBatches.Least));
        }

        [Test]
        public void ASlowFrameGivesTheImportThreeQuartersOfTheTime()
        {
            // The player of #1100: a batch of 80 ms in a frame of 400 ms. The other 320 ms are drawing and the
            // simulation; the next batch may take three times that, so the import has 3/4 of the time, not 1/5.
            Assert.That(ImportBatches.BudgetFor(0.4, 0.08), Is.EqualTo(ImportBatches.MostBudget).Within(1e-9), "capped: 0.96 s would be too long");
            Assert.That(ImportBatches.BudgetFor(0.18, 0.08), Is.EqualTo(0.3).Within(1e-9));
            double share = 0.3 / (0.3 + 0.1);
            Assert.That(share, Is.EqualTo(ImportBatches.Share).Within(1e-9));
        }

        [Test]
        public void AQuickFrameKeepsTheBudgetAndNothingMeasuredKeepsItToo()
        {
            Assert.That(ImportBatches.BudgetFor(0.09, 0.08), Is.EqualTo(ImportBatches.Budget), "the benchmark's case: little else in the frame");
            Assert.That(ImportBatches.BudgetFor(0, 0.08), Is.EqualTo(ImportBatches.Budget));
            Assert.That(ImportBatches.BudgetFor(double.NaN, 0.08), Is.EqualTo(ImportBatches.Budget));
            Assert.That(ImportBatches.BudgetFor(double.PositiveInfinity, 0.08), Is.EqualTo(ImportBatches.Budget));
            Assert.That(ImportBatches.BudgetFor(0.05, 0.2), Is.EqualTo(ImportBatches.Budget), "a frame shorter than its batch (measured apart) is no slower");
        }

        [Test]
        public void ASlowPlayerSettlesOnLongerBatches()
        {
            // 0.2 ms a street and 300 ms of drawing a frame: the batches grow until each takes the most budget.
            int batch = ImportBatches.First;
            for (int i = 0; i < 20; i++)
            {
                double apply = batch * 0.0002;
                batch = ImportBatches.Next(batch, apply, ImportBatches.BudgetFor(apply + 0.3, apply));
            }

            Assert.That(batch, Is.EqualTo((int)(ImportBatches.MostBudget / 0.0002)).Within(1));
        }

        [Test]
        public void ItSettlesWhereABatchTakesTheBudget()
        {
            // A machine laying a street in 0.2 ms: batches settle at the budget's 400 streets, whatever they started at.
            int batch = ImportBatches.First;
            for (int i = 0; i < 20; i++) batch = ImportBatches.Next(batch, batch * 0.0002);
            Assert.That(batch, Is.EqualTo(400).Within(1));
        }

        [Test]
        public void TheBedsOfABatchAreSizedToGradeInTheirBudget()
        {
            // #1238: 1500 m of bed graded in 3 s; the next batch gets half as much (twice at most), then settles at the pace.
            Assert.That(ImportBatches.NextBedMetres(1500, 1500, 3.0), Is.EqualTo(750));
            double cap = ImportBatches.FirstBedMetres;
            for (int i = 0; i < 20; i++) cap = ImportBatches.NextBedMetres(cap, cap, cap / 4000.0);
            Assert.That(cap, Is.EqualTo(4000 * ImportBatches.BedBudget).Within(1));
            Assert.That(ImportBatches.NextBedMetres(1000, 1000, ImportBatches.BedBudget / 10), Is.EqualTo(2000), "grows by twice at most");
        }

        [Test]
        public void ABatchWithNoBedOrNoTimeKeepsTheCap()
        {
            Assert.That(ImportBatches.NextBedMetres(1200, 0, 2.0), Is.EqualTo(1200));
            Assert.That(ImportBatches.NextBedMetres(1200, 800, 0), Is.EqualTo(1200));
            Assert.That(ImportBatches.NextBedMetres(1200, 800, double.NaN), Is.EqualTo(1200));
            Assert.That(ImportBatches.NextBedMetres(0, 0, 0), Is.EqualTo(ImportBatches.FirstBedMetres));
            Assert.That(ImportBatches.NextBedMetres(300, 300, 100), Is.EqualTo(ImportBatches.LeastBedMetres));
        }

        static OsmStreetPiece Piece(int edge, string highway, float x, float length)
        {
            var from = new Vector2(x, 0f);
            var to = new Vector2(x + length, 0f);
            return new OsmStreetPiece
            {
                Edge = edge,
                Profile = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = highway, ["lanes"] = "2" }),
                A = from, B = Vector2.Lerp(from, to, 1f / 3f), C = Vector2.Lerp(from, to, 2f / 3f), D = to,
                Points = new[] { from, Vector2.Lerp(from, to, 0.5f), to },
            };
        }

        [Test]
        public void ABatchIsCutShortAtItsMetresOfBedAndKeepsItsStreetsWhole()
        {
            // Motorway streets of two 300 m pieces, residential streets between them: only the motorway's metres count.
            var pieces = new List<OsmStreetPiece>();
            for (int s = 0; s < 6; s++)
            {
                string highway = s % 2 == 0 ? "motorway" : "residential";
                pieces.Add(Piece(s, highway, s * 600f, 300f));
                pieces.Add(Piece(s, highway, s * 600f + 300f, 300f));
            }

            Assert.That(OsmStreetNetwork.BedMetres(pieces[0]), Is.EqualTo(300).Within(0.01));
            Assert.That(OsmStreetNetwork.BedMetres(pieces[2]), Is.EqualTo(0));
            Assert.That(OsmStreetNetwork.NextBatch(pieces, 0, 100, double.PositiveInfinity), Is.EqualTo(12));
            // 600 m of motorway in the first street; the second motorway street would run over 1000 m.
            Assert.That(OsmStreetNetwork.NextBatch(pieces, 0, 100, 1000), Is.EqualTo(4));
            Assert.That(OsmStreetNetwork.NextBatch(pieces, 0, 100, 1200), Is.EqualTo(8), "two motorway streets, and the residential one after");
            // A street over the cap on its own still goes, whole.
            Assert.That(OsmStreetNetwork.NextBatch(pieces, 0, 100, 100), Is.EqualTo(2), "the first street alone");
            Assert.That(OsmStreetNetwork.NextBatch(pieces, 0, 1, 1e9), Is.EqualTo(2), "a street is never split");
        }
    }
}
