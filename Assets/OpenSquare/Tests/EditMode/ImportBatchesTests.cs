using NUnit.Framework;
using OpenSquare.Core.Roads;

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
    }
}
