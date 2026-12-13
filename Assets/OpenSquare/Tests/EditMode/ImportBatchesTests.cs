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
        public void ItSettlesWhereABatchTakesTheBudget()
        {
            // A machine laying a street in 0.2 ms: batches settle at the budget's 400 streets, whatever they started at.
            int batch = ImportBatches.First;
            for (int i = 0; i < 20; i++) batch = ImportBatches.Next(batch, batch * 0.0002);
            Assert.That(batch, Is.EqualTo(400).Within(1));
        }
    }
}
