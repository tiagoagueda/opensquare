using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Tests
{
    /// <summary>A bridge over its life (#1765): which pieces are one bridge, its parts, limits, works, and what wind, floods, ships and tsunamis do. Unity-free.</summary>
    public class BridgeLifeTests
    {
        const long Year = 365;

        static BridgePiece Piece(int start, int end, double x = 1.0, double z = 0.0, int carrier = -1) => new BridgePiece
        {
            Start = start, End = end, ReachesStart = true, ReachesEnd = true, StartX = x, StartZ = z, EndX = -x, EndZ = -z, Carrier = carrier,
        };

        [Test]
        public void PiecesEndToEndAndTheDecksTheyCarryAreOneBridge()
        {
            Assert.That(BridgeStretches.Group(new[] { Piece(0, 1), Piece(1, 2), Piece(8, 9, carrier: 0), Piece(5, 6) }), Is.EqualTo(new[] { 0, 0, 0, 3 }));
            BridgePiece ashore = Piece(1, 2);
            ashore.ReachesStart = false;
            Assert.That(BridgeStretches.Group(new[] { Piece(0, 1), ashore }), Is.EqualTo(new[] { 0, 1 }), "a deck that stops short of the junction is another bridge");
            Assert.That(BridgeStretches.Group(null), Is.Empty);
        }

        [Test]
        public void TwoDecksJoinRoundABendButASlipRoadIsABridgeOfItsOwn()
        {
            Assert.That(BridgeStretches.Group(new[] { Piece(0, 1), Piece(1, 2, 0.0, 1.0) }), Is.EqualTo(new[] { 0, 0 }), "only two meet: one bridge whatever the bend");
            Assert.That(BridgeStretches.Group(new[] { Piece(0, 1), Piece(1, 3, 0.8, 0.6), Piece(1, 2) }), Is.EqualTo(new[] { 0, 1, 0 }), "the straightest run on");
        }

        [Test]
        public void PartsWearOutAndAreRenewedOnTheirOwn()
        {
            var rules = new BridgeUpkeep();
            BridgeCell c = BridgeCell.New(0);
            Assert.That(rules.Worn(c, 19 * Year, true), Is.EqualTo(BridgeParts.None));
            Assert.That(rules.Worn(c, 20 * Year, true), Is.EqualTo(BridgeParts.Joints));
            Assert.That(rules.Worn(c, 40 * Year, true), Is.EqualTo(BridgeParts.All));
            Assert.That(rules.Worn(c, 40 * Year, false), Is.EqualTo(BridgeParts.Deck | BridgeParts.Joints), "no machinery without a movable span");
            BridgeUpkeep.Renewed(ref c, BridgeParts.Deck, 40 * Year);
            Assert.That(rules.Worn(c, 40 * Year, false), Is.EqualTo(BridgeParts.Joints));
            Assert.That(c.BuiltDay, Is.Zero, "the bridge is as old as it was");

            Assert.That(rules.Tells(c, BridgeParts.Joints, 20 * Year - 1, 20 * Year), Is.True);
            Assert.That(rules.Tells(c, BridgeParts.Joints, 20 * Year, 20 * Year + 1), Is.False, "said once");
            Assert.That(rules.Tells(c, BridgeParts.Joints, 25 * Year - 1, 25 * Year), Is.True, "and again five years on");
        }

        [Test]
        public void RenewingADeckCostsAShareOfANewOneAndWorksByHalvesOrAtNightTakeLonger()
        {
            var rules = new BridgeUpkeep();
            var bridges = new BridgeRules();
            long whole = (long)(1_000 * bridges.CostOf(BridgeType.Viaduct) * 100.0);
            Assert.That(rules.RenewalCents(BridgeParts.Deck, 1_000, 10, 0, bridges), Is.EqualTo(whole * rules.DeckRenewalPermille / 1000).Within(1));
            Assert.That(rules.RenewalCents(BridgeParts.Machinery, 1_000, 10, 0, bridges), Is.Zero);
            Assert.That(rules.RenewalDays(BridgeParts.Deck, 1_000, 0), Is.EqualTo(22), "1000 m² off at 87 a day and on at 102");
            Assert.That(rules.RenewalDays(BridgeParts.Joints, 1_000, 0), Is.EqualTo(6));

            var works = new RoadWorksRules();
            Assert.That(BridgeUpkeep.Done(BridgeWorksWay.Full, 1_000, 10, 3.0, works), Is.EqualTo((1_000L, 10)));
            (long half, int halfDays) = BridgeUpkeep.Done(BridgeWorksWay.Half, 1_000, 10, 3.0, works);
            Assert.That(half, Is.GreaterThan(1_000));
            Assert.That(halfDays, Is.GreaterThan(10));
            Assert.That(BridgeUpkeep.Done(BridgeWorksWay.Nights, 1_000, 10, 3.0, works), Is.EqualTo((1_000L, 30)));
        }

        [Test]
        public void ConditionPutsLimitsOnABridgeAndThePlayersMayBeStricter()
        {
            var rules = new BridgeUpkeep();
            Assert.That(BridgeUpkeep.Rating(1f), Is.EqualTo(9));
            Assert.That(rules.LimitAt(1f), Is.EqualTo(BridgeLimit.None));
            Assert.That(rules.LimitAt(4f / 9f), Is.EqualTo(BridgeLimit.None));
            Assert.That(rules.LimitAt(3f / 9f), Is.EqualTo(BridgeLimit.NoLorries));
            Assert.That(rules.LimitAt(2f / 9f), Is.EqualTo(BridgeLimit.Half));
            Assert.That(rules.LimitAt(0f), Is.EqualTo(BridgeLimit.Closed));
            Assert.That(BridgeUpkeep.BanOf(BridgeLimit.NoLorries), Is.EqualTo(LorryBan.All));
            var c = new BridgeCell { Found = BridgeLimit.NoLorries, Posted = BridgeLimit.None };
            Assert.That(c.Limit, Is.EqualTo(BridgeLimit.NoLorries), "what its condition asks for cannot be waived");
            c.Posted = BridgeLimit.Closed;
            Assert.That(c.Limit, Is.EqualTo(BridgeLimit.Closed));
        }

        [Test]
        public void ASeriousBridgeIsInspectedEveryYear()
        {
            var rules = new BridgeUpkeep();
            BridgeCell c = BridgeCell.New(0);
            Assert.That(rules.InspectionYearsOf(c), Is.EqualTo(rules.InspectionYearsHere));
            c.Decay = 0.7f;
            Assert.That(rules.InspectionYearsOf(c), Is.EqualTo(1));
        }

        [Test]
        public void ABridgeOfAnOlderSaveKeepsItsRulesUntilWorksAreOrdered()
        {
            var rules = new BridgeUpkeep();
            BridgeCell c = BridgeCell.New(0), young = BridgeCell.New(0);
            c.Decay = 0.7f;
            c.Old = true;
            Assert.That(rules.InspectionYearsOf(c), Is.EqualTo(6));
            Assert.That(BridgeCell.Worse(c, young).AsBefore, Is.True, "a piece built on to it does not change its rules");
            c.RenewalDay = 100;
            Assert.That(rules.InspectionYearsOf(c), Is.EqualTo(1), "a renewal is ordered");
            c.RenewalDay = 0;
            Assert.That(c.AsBefore, Is.True, "and cancelled");
            c.Tapped = true;
            c.Ordered();
            Assert.That(rules.InspectionYearsOf(c), Is.EqualTo(1));
            Assert.That(c.Tapped, Is.True, "works on it take no building's supply away");
        }

        [Test]
        public void ABridgeIsAsGuardedAsItsBarestPier()
        {
            BridgeCell guarded = BridgeCell.New(0), bare = BridgeCell.New(0), later = BridgeCell.New(0);
            guarded.GuardsDay = 10;
            later.GuardsDay = 20;
            Assert.That(BridgeCell.Worse(guarded, bare).Guarded(100), Is.False, "a pier built since has none");
            Assert.That(BridgeCell.Worse(bare, guarded).Guarded(100), Is.False);
            Assert.That(BridgeCell.Worse(guarded, later).GuardsDay, Is.EqualTo(20));
        }

        [Test]
        public void ThePlannedWayIsThatOfThePieceWithThePlan()
        {
            BridgeCell none = BridgeCell.New(0), plan = BridgeCell.New(0);
            (plan.RenewalDay, plan.Planned, plan.PlannedWay) = (50, BridgeParts.Deck, BridgeWorksWay.Nights);
            Assert.That(BridgeCell.Worse(none, plan).PlannedWay, Is.EqualTo(BridgeWorksWay.Nights));
            Assert.That(BridgeCell.Worse(plan, none).PlannedWay, Is.EqualTo(BridgeWorksWay.Nights));
        }

        [Test]
        public void AnUndoneWideningForgetsOnlyTheDeckItBuilt()
        {
            BridgeCell c = BridgeCell.New(0);
            c.Resize(10f, 15f);
            c.Resize(15f, 10f);
            Assert.That(c.BuiltWidth, Is.EqualTo(15f), "made narrower: the deck is still there");
            c.Unwiden(15f);
            Assert.That(c.BuiltWidth, Is.Zero, "undone: it is not");

            // Built 20 wide, made 10, then 25: undone, the deck of 20 is still there.
            c = BridgeCell.New(0);
            c.Resize(20f, 10f);
            c.Resize(10f, 25f);
            Assert.That(c.BuiltWidth, Is.Zero);
            c.Resize(25f, 10f);
            c.Unwiden(25f);
            Assert.That(c.BuiltWidth, Is.EqualTo(20f));

            // Made wider on deck that was there: undoing that forgets nothing.
            c.Resize(10f, 15f);
            c.Resize(15f, 10f);
            c.Unwiden(15f);
            Assert.That(c.BuiltWidth, Is.EqualTo(20f));

            // Widened, narrowed, both undone: nothing is left to widen onto.
            c = BridgeCell.New(0);
            c.Resize(10f, 15f);
            c.Resize(15f, 12f);
            c.Resize(12f, 15f);
            c.Resize(15f, 10f);
            c.Unwiden(15f);
            Assert.That(c.BuiltWidth, Is.Zero);
        }

        [Test]
        public void GuardsStandClearOfTheDeckOfOneAnotherAndOfShortSpans()
        {
            foreach (float span in new[] { 30f, 100f, 600f })
            {
                float radius = BridgeGuards.RadiusAt(span);
                Assert.That(radius, Is.LessThanOrEqualTo(BridgeGuards.Radius));
                for (int i = 0; i < BridgeGuards.PerPier; i++)
                {
                    (float along, float across) = BridgeGuards.At(i, radius, 10f);
                    Assert.That(System.Math.Abs(across) - radius, Is.GreaterThan(10f), "beside the deck");
                    Assert.That(System.Math.Abs(along), Is.GreaterThan(radius), "two do not touch");
                    Assert.That(System.Math.Abs(along) + radius, Is.LessThan(span * 0.3f), "a way through is left");
                }
            }

            Assert.That(BridgeGuards.RadiusAt(600f), Is.EqualTo(BridgeGuards.Radius));
        }

        [Test]
        public void TheWorseOfTwoPiecesSpeaksForTheBridge()
        {
            BridgeCell a = BridgeCell.New(100), b = BridgeCell.New(50);
            a.Decay = 0.5f;
            b.Works = BridgeWorksKind.Repair;
            b.Posted = BridgeLimit.Half;
            BridgeCell both = BridgeCell.Worse(a, b);
            Assert.That(both.BuiltDay, Is.EqualTo(50));
            Assert.That(both.Decay, Is.EqualTo(0.5f));
            Assert.That(both.Works, Is.EqualTo(BridgeWorksKind.Repair));
            Assert.That(both.Limit, Is.EqualTo(BridgeLimit.Half));
        }

        [Test]
        public void WideningTakesAsLongAsThatMuchBridgeAndLongerByHalves()
        {
            var works = new RoadWorksRules();
            var q = new BridgeQuantities { Count = 1, Length = 100, DeckArea = 300, Piers = 2, PierMetres = 20 };
            Assert.That(works.WideningDays(q, false), Is.EqualTo((int)System.Math.Ceiling(works.StructureDays(q))));
            Assert.That(works.WideningDays(q, true), Is.GreaterThan(works.WideningDays(q, false)));
            Assert.That(new BridgeUpkeep().WideningPermille, Is.GreaterThan(1_000), "dearer than the same deck on a new bridge");
        }

        [Test]
        public void TakingABridgeDownCostsByItsDeckAndMoreOverWater()
        {
            var rules = new BridgeUpkeep();
            long land = rules.RemovalCents(1_000, 0), water = rules.RemovalCents(1_000, 1_000);
            Assert.That(land, Is.GreaterThan(0));
            Assert.That(water, Is.GreaterThan(land));
            Assert.That(rules.RemovalCents(1_000, 5_000), Is.EqualTo(water), "no more over water than there is");
            Assert.That(rules.RemovalDays(1_000), Is.EqualTo(12));
        }

        [Test]
        public void WindKeepsLorriesOffAndThenEveryone()
        {
            var rules = new BridgeUpkeep();
            Assert.That(rules.WindAt(20.9f), Is.EqualTo(BridgeShut.None));
            Assert.That(rules.WindAt(21f), Is.EqualTo(BridgeShut.WindLorries));
            Assert.That(rules.WindAt(25f), Is.EqualTo(BridgeShut.Wind));
        }

        [Test]
        public void FloodsDigAtPiersAndBringDownOnlyWornBridges()
        {
            double hole = BridgeUpkeep.ScourDepth(2.0, 5.0, 2.0);
            Assert.That(hole, Is.EqualTo(3.55).Within(0.05), "HEC-18 for a 2 m round pier in 5 m of water at 2 m/s");
            Assert.That(BridgeUpkeep.ScourDepth(2.0, 5.0, 0.0), Is.Zero);
            Assert.That(BridgeUpkeep.FloodFailure(4, 1000, 1), Is.Zero);
            Assert.That(BridgeUpkeep.FloodFailure(1, 100, 1), Is.EqualTo(0.05));
            Assert.That(BridgeUpkeep.FloodFailure(1, 100, 3), Is.EqualTo(0.0125));
            Assert.That(BridgeUpkeep.FloodFailure(1, 50, 1), Is.Zero);
        }

        [Test]
        public void ATsunamiMovesOnlyADeckItReaches()
        {
            Assert.That(BridgeUpkeep.WashedAway(5.0, 6.0), Is.Zero);
            double low = BridgeUpkeep.WashedAway(10.0, 6.0), high = BridgeUpkeep.WashedAway(10.0, 1.0);
            Assert.That(low, Is.GreaterThan(0.0));
            Assert.That(high, Is.GreaterThan(low));
        }

        [Test]
        public void GuardsKeepShipsOffAndWornMachinerySticksMoreOften()
        {
            var rules = new BridgeUpkeep();
            Assert.That(rules.StrikeChance(false) * BridgeUpkeep.DaysPerYear, Is.EqualTo(0.001).Within(1e-9));
            Assert.That(rules.StrikeChance(true), Is.Zero);
            Assert.That(rules.GuardWorksDays(2), Is.EqualTo(720));
            Assert.That(rules.StuckShare(0), Is.EqualTo(rules.StuckNew).Within(1e-9));
            Assert.That(rules.StuckShare(200), Is.EqualTo(rules.StuckWorn).Within(1e-9));
            Assert.That(rules.StuckHours(0), Is.LessThan(rules.StuckHours(1)));
        }

        [Test]
        public void ABridgeIsDrawnPiersFirstThenItsSpansFromBothEnds()
        {
            BridgeStages quarter = BridgeStages.Building(5, 0.25);
            Assert.That(quarter.Piers, Is.EqualTo(5));
            Assert.That(quarter.Laid, Is.Zero);
            BridgeStages late = BridgeStages.Building(5, 0.8);
            Assert.That(late.Piers, Is.EqualTo(BridgeStages.PierSteps));
            Assert.That(new[] { late.Stands(0), late.Stands(1), late.Stands(2), late.Stands(3), late.Stands(4) }, Is.EqualTo(new[] { true, true, false, false, true }));
            Assert.That(BridgeStages.Building(5, 1.0).IsWhole, Is.True);
            Assert.That(BridgeStages.Building(5, 1.0).Stamp, Is.Zero);

            BridgeStages fallen = BridgeStages.FallenOf(new[] { 30f, 80f, 30f });
            Assert.That(fallen.Stands(1), Is.False);
            Assert.That(fallen.Stands(0) && fallen.Stands(2), Is.True);
            Assert.That(fallen.IsWhole, Is.False);
        }

        [Test]
        public void ACopyOfTheRulesIsItsOwn()
        {
            var rules = new BridgeUpkeep();
            BridgeUpkeep copy = rules.Clone();
            copy.UpkeepPerSquareMetreYearCents[0] = 1;
            Assert.That(rules.UpkeepPerSquareMetreYearCents[0], Is.Not.EqualTo(1));
        }
    }
}
