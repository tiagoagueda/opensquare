using NUnit.Framework;
using OpenSquare.Core.Disasters;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Ground that moves (issues #838, #839): how far the ground moved under a
    /// thing, what becomes of it by its kind, what a crater's bowl takes, and
    /// the new damage targets in the shared model. Pure; runs in Unity and
    /// with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class GroundMoveTests
    {
        /// <summary>A 5 by 5 grid of 10 m cells from (0, 0), each sample's change its i metres.</summary>
        static GroundChange Ramp()
        {
            var g = new GroundChange(0f, 0f, 10f, 5, 5);
            for (int j = 0; j < 5; j++)
            {
                for (int i = 0; i < 5; i++) g.Set(i, j, i);
            }

            return g;
        }

        [Test]
        public void ChangeIsInterpolatedBetweenSamples()
        {
            GroundChange g = Ramp();
            Assert.That(g.At(0f, 0f), Is.EqualTo(0f).Within(1e-5));
            Assert.That(g.At(20f, 20f), Is.EqualTo(2f).Within(1e-5));
            Assert.That(g.At(25f, 7f), Is.EqualTo(2.5f).Within(1e-5), "half way between samples, half way between their changes");
            Assert.That(g.MaxAbs, Is.EqualTo(4f));
            Assert.That(g.At(500f, 500f), Is.EqualTo(0f), "nothing moved outside the area");
            Assert.That(g.Covers(40f, 40f), Is.True);
            Assert.That(g.Covers(60f, 40f), Is.False);
        }

        [Test]
        public void AnEmptyChangeIsNone()
        {
            var g = new GroundChange(0f, 0f, 8f, 3, 3);
            Assert.That(g.None, Is.True);
            g.Set(1, 1, -0.2f);
            Assert.That(g.None, Is.False);
            Assert.That(g.MaxAbs, Is.EqualTo(0.2f).Within(1e-6));
        }

        [Test]
        public void MoveOfAThingIsItsMeanSpreadAndLargest()
        {
            GroundChange g = Ramp();
            GroundMove m = GroundMove.Of(g, new[] { (10f, 10f), (30f, 10f) });
            Assert.That(m.Mean, Is.EqualTo(2f).Within(1e-5));
            Assert.That(m.Uneven, Is.EqualTo(2f).Within(1e-5));
            Assert.That(m.MaxAbs, Is.EqualTo(3f).Within(1e-5));
        }

        [Test]
        public void SmallMovesReseatLargeOnesWreck()
        {
            Assert.That(GroundMoveRules.Decide(GroundThing.Structure, new GroundMove { Mean = 0.001f, MaxAbs = 0.001f }), Is.EqualTo(GroundOutcome.Stays));
            Assert.That(GroundMoveRules.Decide(GroundThing.Structure, new GroundMove { Mean = 0.8f, MaxAbs = 0.8f, Uneven = 0.1f }), Is.EqualTo(GroundOutcome.Reseated));
            Assert.That(GroundMoveRules.Decide(GroundThing.Structure, new GroundMove { Mean = 1.5f, MaxAbs = 1.5f }), Is.EqualTo(GroundOutcome.Wrecked));
            Assert.That(GroundMoveRules.Decide(GroundThing.Structure, new GroundMove { Mean = -1.5f, MaxAbs = 1.5f }), Is.EqualTo(GroundOutcome.Wrecked), "sinking as rising");
            Assert.That(GroundMoveRules.Decide(GroundThing.Structure, new GroundMove { Mean = 0.4f, MaxAbs = 0.7f, Uneven = 0.6f }), Is.EqualTo(GroundOutcome.Wrecked), "tilted");
        }

        [Test]
        public void ARoadTakesLessThanAHouse()
        {
            var move = new GroundMove { Mean = 0.7f, MaxAbs = 0.7f };
            Assert.That(GroundMoveRules.Decide(GroundThing.Structure, move), Is.EqualTo(GroundOutcome.Reseated));
            Assert.That(GroundMoveRules.Decide(GroundThing.Road, move), Is.EqualTo(GroundOutcome.Wrecked));
            Assert.That(GroundMoveRules.LimitM(GroundThing.Road), Is.LessThan(GroundMoveRules.LimitM(GroundThing.Structure)));
        }

        [Test]
        public void PolesAndTreesHaveTheirOwnLimits()
        {
            Assert.That(GroundMoveRules.Decide(GroundThing.Pole, new GroundMove { Mean = 1.8f, MaxAbs = 1.8f, Uneven = 5f }), Is.EqualTo(GroundOutcome.Reseated), "a pole does not tilt apart");
            Assert.That(GroundMoveRules.Decide(GroundThing.Pole, new GroundMove { Mean = 2.5f, MaxAbs = 2.5f }), Is.EqualTo(GroundOutcome.Wrecked));
            Assert.That(GroundMoveRules.Decide(GroundThing.Tree, new GroundMove { Mean = 1f, MaxAbs = 1f }), Is.EqualTo(GroundOutcome.Reseated));
            Assert.That(GroundMoveRules.Decide(GroundThing.Tree, new GroundMove { Mean = -2f, MaxAbs = 2f }), Is.EqualTo(GroundOutcome.Removed), "a tree is uprooted, not wrecked");
        }

        [Test]
        public void TheBowlIsDugOutToTheRim()
        {
            var crater = new MeteorCrater { DiameterM = 1000, FloorDepthM = 150, RimHeightM = 30 };
            Assert.That(CraterClearing.DugOut(crater, 0), Is.True);
            Assert.That(CraterClearing.DugOut(crater, 499), Is.True);
            Assert.That(CraterClearing.DugOut(crater, 501), Is.False, "the rim and the ejecta raise the ground; what stands there is re-seated or wrecked");
            Assert.That(CraterClearing.DugOut(new MeteorCrater(), 0), Is.False, "an airburst digs nothing");
            // The ground the dig moves reaches three radii; the bowl is the part that goes down.
            Assert.That(crater.ShapeAt(200), Is.LessThan(0));
            Assert.That(crater.ShapeAt(700), Is.GreaterThan(0));
            Assert.That(crater.ShapeAt(1500), Is.EqualTo(0));
        }

        [Test]
        public void StructuresReachTheNewTargetsAndAnyAddedLater()
        {
            Assert.That(DamageRules.Reaches(DamageTargets.Structures, DamageTarget.Facility), Is.True);
            Assert.That(DamageRules.Reaches(DamageTargets.Structures, DamageTarget.Asset), Is.True);
            Assert.That(DamageRules.Reaches(DamageTargets.Structures, DamageTarget.Transport), Is.True);
            Assert.That(DamageRules.Reaches(DamageTargets.Structures, (DamageTarget)7), Is.True, "a kind added later");
            Assert.That(DamageRules.Reaches(DamageTargets.Structures, DamageTarget.Building), Is.False);
            Assert.That(DamageRules.Reaches(DamageTargets.Structures, DamageTarget.Road), Is.False);
            Assert.That(DamageRules.Reaches(DamageTargets.All, (DamageTarget)7), Is.True);
            Assert.That(DamageRules.IsStructure(DamageTarget.Facility), Is.True);
            Assert.That(DamageRules.IsStructure(DamageTarget.Line), Is.False);
            Assert.That(DamageRules.VulnerabilityPermille(DamageTarget.Facility, DisasterHazard.Shaking),
                Is.EqualTo(DamageRules.VulnerabilityPermille(DamageTarget.Building, DisasterHazard.Shaking)), "a facility is as fragile as a building");
        }

        [Test]
        public void TheTollCountsFacilitiesAsBuildings()
        {
            var city = new CityDamage();
            var summary = new DamageSummary();
            summary.Add(city.Damage(new DamageHit { Target = DamageTarget.Facility, Id = 1, SeverityPermille = 1000, Size = 100f, ValueCents = 1_000_000 }, 1));
            summary.Add(city.Damage(new DamageHit { Target = DamageTarget.Transport, Id = 2, SeverityPermille = 300, Size = 100f }, 1));
            summary.Add(city.Damage(new DamageHit { Target = DamageTarget.Asset, Id = 3, SeverityPermille = 300, Size = 4f }, 1));
            summary.Add(city.Damage(new DamageHit { Target = DamageTarget.Line, Id = 4, SeverityPermille = 1000, Size = 10f }, 1));
            Assert.That(summary.Facilities, Is.EqualTo(1));
            Assert.That(summary.Transport, Is.EqualTo(1));
            Assert.That(summary.Assets, Is.EqualTo(1));
            Assert.That(summary.Lines, Is.EqualTo(1));
            Assert.That(summary.Things, Is.EqualTo(4));
            Assert.That(summary.Toll.Destroyed, Is.EqualTo(1), "the facility; a line adds only its cost");
            Assert.That(summary.Toll.Damaged, Is.EqualTo(2));
            Assert.That(summary.Toll.CostCents, Is.GreaterThan(1_000_000));
        }
    }
}
