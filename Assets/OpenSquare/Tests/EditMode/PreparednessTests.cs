using NUnit.Framework;
using OpenSquare.Core.Disasters;

namespace OpenSquare.Tests
{
    /// <summary>How ready the city is for each risk (issue #770): the weighted factors and their levels.</summary>
    public class PreparednessTests
    {
        static int? Only(ReadinessFactor wanted, int bp, ReadinessFactor factor) => factor == wanted ? bp : (int?)null;

        [Test]
        public void TheScoreIsTheWeightedAverageOfTheFactorsThatApply()
        {
            // River flood: walls 4, warnings 3, shelter 2; no shelter figure here.
            RiskReadiness r = Preparedness.Score(DisasterIds.RiverFlood, f =>
                f == ReadinessFactor.FloodWalls ? 10_000 : f == ReadinessFactor.Warning ? 3_000 : (int?)null);
            Assert.That(r.ScoreBp, Is.EqualTo((10_000 * 4 + 3_000 * 3) / 7));
            Assert.That(r.Factors.Count, Is.EqualTo(2));
            Assert.That(r.Level, Is.EqualTo(ReadinessLevel.Good));
        }

        [Test]
        public void NoFactorThatAppliesNoScore()
        {
            Assert.That(Preparedness.Score(DisasterIds.Drought, _ => null), Is.Null);
            Assert.That(Preparedness.Score(DisasterIds.Drought, f => Only(ReadinessFactor.Water, 2_500, f)).Level, Is.EqualTo(ReadinessLevel.Poor));
        }

        [Test]
        public void EveryKindHasFactorsAModsKindTheGeneralOnes()
        {
            foreach (string kind in new[]
            {
                DisasterIds.RiverFlood, DisasterIds.CoastalFlood, DisasterIds.Earthquake, DisasterIds.Wildfire, DisasterIds.Storm,
                DisasterIds.Tornado, DisasterIds.Landslide, DisasterIds.Drought, DisasterIds.Tsunami, DisasterIds.Epidemic,
                DisasterIds.Volcano, DisasterIds.Meteor, DisasterIds.DamBreak, "mod.locusts",
            })
            {
                Assert.That(Preparedness.WeightsOf(kind).Count, Is.GreaterThan(0), kind);
                Assert.That(Preparedness.Score(kind, _ => 20_000).ScoreBp, Is.EqualTo(10_000), kind);
                Assert.That(Preparedness.Score(kind, _ => -5).ScoreBp, Is.EqualTo(0), kind);
            }
        }

        [Test]
        public void TheLevelsStartAtFortyAndSeventyPerCent()
        {
            Assert.That(Preparedness.LevelOf(3_999), Is.EqualTo(ReadinessLevel.Poor));
            Assert.That(Preparedness.LevelOf(4_000), Is.EqualTo(ReadinessLevel.Fair));
            Assert.That(Preparedness.LevelOf(6_999), Is.EqualTo(ReadinessLevel.Fair));
            Assert.That(Preparedness.LevelOf(7_000), Is.EqualTo(ReadinessLevel.Good));
        }

        [Test]
        public void ALineIsNearAlongItsWholeLengthNotOnlyAtItsPoints()
        {
            float[] xs = { 0f, 1_000f }, zs = { 0f, 0f };
            Assert.That(Preparedness.LineWithin(xs, zs, 500f, 140f, 150f), Is.True);
            Assert.That(Preparedness.LineWithin(xs, zs, 500f, 160f, 150f), Is.False);
            Assert.That(Preparedness.LineWithin(xs, zs, 1_200f, 0f, 150f), Is.False);
            Assert.That(Preparedness.LineWithin(null, null, 0f, 0f, 150f), Is.False);
        }

        [Test]
        public void SheltersAreMeasuredAgainstATenthOfTheResidents()
        {
            Assert.That(Preparedness.ShelterBp(50, 1_000), Is.EqualTo(5_000));
            Assert.That(Preparedness.ShelterBp(500, 1_000), Is.EqualTo(10_000));
            Assert.That(Preparedness.ShelterBp(0, 1_000), Is.EqualTo(0));
            Assert.That(Preparedness.ShelterBp(0, 0), Is.EqualTo(10_000));
        }
    }
}
