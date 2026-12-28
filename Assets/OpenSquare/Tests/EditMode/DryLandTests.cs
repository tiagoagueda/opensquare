using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Land below sea level is land unless water stands on it (issue #1820), Unity-free.</summary>
    public class DryLandTests
    {
        [Test]
        public void APolderIsDryBesideItsCanalAndTheSeaBedIsNot()
        {
            Assert.That(DryLand.IsDry(-4f, float.NaN), Is.True, "a polder");
            Assert.That(DryLand.IsDry(-427f, float.NaN), Is.True, "the Dead Sea shore");
            Assert.That(DryLand.IsDry(-4f, -4.5f), Is.True, "the canal beside it lies lower");
            Assert.That(DryLand.IsDry(-6.5f, -4.5f), Is.False, "the canal's bed");
            Assert.That(DryLand.IsDry(-0.4f, 0f), Is.False, "the sea bed, also where the tide lays it bare");
        }

        [Test]
        public void TheHighestWaterRoundAPointCounts()
        {
            Assert.That(DryLand.Highest(float.NaN, float.NaN, float.NaN, float.NaN), Is.NaN);
            Assert.That(DryLand.Highest(float.NaN, -4f, float.NaN, float.NaN), Is.EqualTo(-4f));
            Assert.That(DryLand.Highest(-4f, float.NaN, 0f, -2f), Is.EqualTo(0f));
        }

        [Test]
        public void PlantsGrowInAPolderAndNotOnATidalFlat()
        {
            Assert.That(DryLand.PlantsGrow(-4f, float.NaN), Is.True, "a polder");
            Assert.That(DryLand.PlantsGrow(-4f, -5f), Is.True, "beside its canal");
            Assert.That(DryLand.PlantsGrow(-0.5f, 0f), Is.False, "a tidal flat");
            Assert.That(DryLand.PlantsGrow(0.1f, 0f), Is.False, "the edge of a beach, or land the tide floods");
            Assert.That(DryLand.PlantsGrow(0.1f, float.NaN), Is.True, "reclaimed land just above the sea");
            Assert.That(DryLand.PlantsGrow(0.1f, -1f), Is.True, "beside its canal");
            Assert.That(DryLand.PlantsGrow(0.1f, 0.2f), Is.False, "under a brook");
            Assert.That(DryLand.PlantsGrow(0.3f, float.NaN), Is.True);
        }

        [Test]
        public void AStreamRisesWithTheTideOnlyBetweenTheSeaAndHighWater()
        {
            Assert.That(WaterShoreLevels.StreamRisesWithTide(0f, 0f, 2f), Is.True, "its mouth");
            Assert.That(WaterShoreLevels.StreamRisesWithTide(1.5f, 0f, 2f), Is.True);
            Assert.That(WaterShoreLevels.StreamRisesWithTide(2.5f, 0f, 2f), Is.False, "above high water");
            Assert.That(WaterShoreLevels.StreamRisesWithTide(-4f, 0f, 2f), Is.False, "a polder's ditch");
            Assert.That(WaterShoreLevels.StreamRisesWithTide(-0.1f, 0f, 2f), Is.False, "inland water nearest to sea level");
        }
    }
}
