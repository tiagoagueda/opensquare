using System;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Changing the lanes of a road in a tunnel that stands (#1758): lanes the dug bores hold, lanes that need wider
    /// bores (tunnel works, their price and days), narrower lanes that leave the bores as dug, and changes of use.
    /// </summary>
    public class TunnelLaneChangesTests
    {
        static readonly TunnelRules Rules = new TunnelRules();
        static readonly DigRates Rates = new DigRates();

        static RoadTunnelNeeds Road(int lanes, float width = 3.5f, float left = 0f, float right = 0f, bool oneWay = false) =>
            new RoadTunnelNeeds { Lanes = lanes, LaneWidth = width, Clearance = 4.7f, OneWay = oneWay, Divided = lanes >= 4, WalkLeft = left, WalkRight = right };

        static TunnelSection Bores(RoadTunnelNeeds road, TunnelShape shape = TunnelShape.Box, TunnelLayout layout = TunnelLayout.SingleBore, float length = 400f) =>
            TunnelProfiles.Road(road, shape, layout, length, DigClass.Soil, Rules);

        // ---- what a change is -------------------------------------------------

        [Test]
        public void TheSameLanesAreNoChangeForTheTunnel()
        {
            TunnelSection two = Bores(Road(2));
            TunnelSection after = TunnelLaneChanges.Cover(two, two);
            Assert.That(TunnelLaneChanges.Same(after, two), Is.True);
            Assert.That(TunnelLaneChanges.Kind(two, two, after, 0), Is.EqualTo(TunnelLaneChangeKind.Same));
            Assert.That(TunnelLaneChanges.Kept(after, two).Kept, Is.False, "nothing to remember: the bores are the ones the lanes need");
        }

        [Test]
        public void LanesTheBoresHoldAreAnOrdinaryRebuildAndTheBoresStayAsDug()
        {
            TunnelSection dug = Bores(Road(4)), needed = Bores(Road(2));
            Assert.That(TunnelLaneChanges.Holds(dug, needed), Is.True);
            TunnelSection after = TunnelLaneChanges.Cover(dug, needed);
            Assert.That(TunnelLaneChanges.Same(after, dug), Is.True, "narrower lanes: nothing is filled in");
            Assert.That(after.InnerWidth, Is.EqualTo(dug.InnerWidth));
            Assert.That(TunnelLaneChanges.Kind(dug, needed, after, 0), Is.EqualTo(TunnelLaneChangeKind.Fits));

            TunnelDugBore kept = TunnelLaneChanges.Kept(after, needed);
            Assert.That(kept.Kept, Is.True, "the bores are more than the lanes need: remembered");
            Assert.That(kept.InnerWidth, Is.EqualTo(dug.InnerWidth));
            Assert.That(kept.Sound(), Is.True);
            Assert.That(TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.Soil, dug, after, 300f, true, Rates), Is.EqualTo(0), "no works, and nothing paid back");
        }

        [Test]
        public void LanesThatNeedMoreAreTunnelWorks()
        {
            TunnelSection dug = Bores(Road(2)), needed = Bores(Road(4));
            Assert.That(TunnelLaneChanges.Holds(dug, needed), Is.False);
            TunnelSection after = TunnelLaneChanges.Cover(dug, needed);
            Assert.That(TunnelLaneChanges.Same(after, needed), Is.True, "as wide as the new lanes need");
            Assert.That(TunnelLaneChanges.Kind(dug, needed, after, 0), Is.EqualTo(TunnelLaneChangeKind.Works));
            Assert.That(TunnelLaneChanges.Kept(after, needed).Kept, Is.False);
        }

        [Test]
        public void WiderSidewalksOrLanesAreWorksToo()
        {
            TunnelSection dug = Bores(Road(2, 3.25f, 2f, 2f));
            TunnelSection wideLanes = Bores(Road(2, 3.75f, 2f, 2f)), wideWalks = Bores(Road(2, 3.25f, 3f, 3f)), narrowWalks = Bores(Road(2, 3.25f, 1.5f, 1.5f));
            Assert.That(TunnelLaneChanges.Kind(dug, wideLanes, TunnelLaneChanges.Cover(dug, wideLanes), 0), Is.EqualTo(TunnelLaneChangeKind.Works));
            Assert.That(TunnelLaneChanges.Kind(dug, wideWalks, TunnelLaneChanges.Cover(dug, wideWalks), 0), Is.EqualTo(TunnelLaneChangeKind.Works));
            Assert.That(TunnelLaneChanges.Kind(dug, narrowWalks, TunnelLaneChanges.Cover(dug, narrowWalks), 0), Is.EqualTo(TunnelLaneChangeKind.Fits));
        }

        [Test]
        public void EquipmentTheRulesAskForIsWorksInBoresThatHold()
        {
            TunnelSection dug = Bores(Road(4)), needed = Bores(Road(2));
            TunnelSection after = TunnelLaneChanges.Cover(dug, needed);
            Assert.That(TunnelLaneChanges.Kind(dug, needed, after, 1), Is.EqualTo(TunnelLaneChangeKind.Works), "the bores hold, but the rules fit them out for more");
            Assert.That(TunnelLaneChanges.Kind(dug, dug, dug, 500), Is.EqualTo(TunnelLaneChangeKind.Works));
        }

        // ---- the bores kept ---------------------------------------------------

        [Test]
        public void TheBoresNeverShrinkThroughAnyRunOfChanges()
        {
            TunnelSection two = Bores(Road(2)), four = Bores(Road(4)), six = Bores(Road(6));
            // Built for four, narrowed to two, widened to six, narrowed to two again.
            TunnelDugBore kept = TunnelLaneChanges.Kept(TunnelLaneChanges.Cover(four, two), two);
            Assert.That(TunnelLaneChanges.Same(TunnelLaneChanges.Cover(kept, two), four), Is.True, "two lanes in the bores of four");
            Assert.That(TunnelLaneChanges.Same(TunnelLaneChanges.Cover(kept, four), four), Is.True, "back to four: nothing to dig");

            TunnelSection wide = TunnelLaneChanges.Cover(kept, six);
            Assert.That(TunnelLaneChanges.Same(wide, six), Is.True);
            kept = TunnelLaneChanges.Kept(wide, six);
            Assert.That(kept.Kept, Is.False);
            kept = TunnelLaneChanges.Kept(TunnelLaneChanges.Cover(wide, two), two);
            Assert.That(kept.InnerWidth, Is.EqualTo(six.InnerWidth), "as dug for six");
        }

        [Test]
        public void TheKeptBoresAreTheSectionTheTunnelHas()
        {
            TunnelSection dug = Bores(Road(4), TunnelShape.Circular), needed = Bores(Road(2), TunnelShape.Circular);
            TunnelSection over = TunnelDugBore.Of(dug).Over(needed);
            Assert.That(over.InnerWidth, Is.EqualTo(dug.InnerWidth));
            Assert.That(over.OuterWidth, Is.EqualTo(dug.OuterWidth));
            Assert.That(over.InnerHeight, Is.EqualTo(dug.InnerHeight));
            Assert.That(over.CentreAbove, Is.EqualTo(dug.CentreAbove));
            Assert.That(over.FreeArea, Is.EqualTo(dug.FreeArea));
            Assert.That(over.Shape, Is.EqualTo(needed.Shape));
            Assert.That(default(TunnelDugBore).Over(needed).InnerWidth, Is.EqualTo(needed.InnerWidth), "nothing kept: what the lanes need");
        }

        [Test]
        public void TwinBoresStayTwoWhenTheLanesNeedOne()
        {
            TunnelSection twin = Bores(Road(4), TunnelShape.Circular, TunnelLayout.TwinBore), one = Bores(Road(2), TunnelShape.Circular);
            Assert.That(twin.Bores, Is.EqualTo(2));
            Assert.That(one.Bores, Is.EqualTo(1));
            TunnelSection after = TunnelLaneChanges.Cover(twin, one);
            Assert.That(after.Bores, Is.EqualTo(2), "the second bore is not filled in");
            Assert.That(after.PerBore, Is.EqualTo(1), "a lane in each");
            Assert.That(TunnelLaneChanges.Kind(twin, one, after, 0), Is.Not.EqualTo(TunnelLaneChangeKind.Same));

            // A single bore whose lanes now need two is works: a second bore is dug.
            TunnelSection grown = TunnelLaneChanges.Cover(one, twin);
            Assert.That(grown.Bores, Is.EqualTo(2));
            Assert.That(TunnelLaneChanges.Kind(one, twin, grown, 0), Is.EqualTo(TunnelLaneChangeKind.Works));
        }

        [Test]
        public void MoreLanesUnderAHigherRoofTakeTheWiderAndTheHigher()
        {
            TunnelSection dug = Bores(Road(2));
            TunnelSection low = Bores(Road(4));
            low.InnerHeight -= 1f;
            low.OuterHeight -= 1f;
            TunnelSection after = TunnelLaneChanges.Cover(dug, low);
            Assert.That(after.InnerWidth, Is.EqualTo(low.InnerWidth));
            Assert.That(after.InnerHeight, Is.EqualTo(dug.InnerHeight).Within(1e-4f), "the roof that is there stays");
            Assert.That(TunnelLaneChanges.Holds(after, low) && TunnelLaneChanges.Holds(after, dug), Is.True);
        }

        [Test]
        public void SavedBoresAreChecked()
        {
            Assert.That(TunnelDugBore.Of(Bores(Road(2))).Sound(), Is.True);
            Assert.That(default(TunnelDugBore).Sound(), Is.False);
            TunnelDugBore bad = TunnelDugBore.Of(Bores(Road(2)));
            bad.InnerWidth = float.NaN;
            Assert.That(bad.Sound(), Is.False);
            bad = TunnelDugBore.Of(Bores(Road(2)));
            bad.OuterWidth = bad.InnerWidth - 1f;
            Assert.That(bad.Sound(), Is.False);
            bad = TunnelDugBore.Of(Bores(Road(2)));
            bad.Bores = 7;
            Assert.That(bad.Sound(), Is.False);
        }

        // ---- changes of use ---------------------------------------------------

        [Test]
        public void AnUnderpassForPeopleCannotTakeVehicles()
        {
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.Road), Is.Not.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.Tram), Is.Not.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.FootCycle), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.Road, TunnelUse.FootCycle), Is.Null, "a road's tunnel closed to cars holds a path");
        }

        [Test]
        public void ARoadsTunnelMadeAStreetForPeopleTakesVehiclesAgain()
        {
            // A road's bores, and the box a path of 3 m would have: the path fits, and the bores stay as dug.
            TunnelSection road = Bores(Road(2)), path = TunnelLineProfiles.Path(3f, 0f, TunnelShape.Box, 400f, Rules);
            TunnelBoreChange toPath = TunnelLaneChanges.Change(road, path);
            Assert.That(toPath.Grows, Is.False);
            Assert.That(toPath.Keep.Kept, Is.True, "the road's bores are kept");

            // Changed back (or undone): what stands holds the road's lanes, so it is no underpass dug for people.
            TunnelSection stands = TunnelLaneChanges.Cover(toPath.Keep, path);
            bool holds = toPath.Keep.Kept && TunnelLaneChanges.Holds(stands, road);
            Assert.That(holds, Is.True);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.Road, holds), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.Tram, holds), Is.Null);
            TunnelBoreChange back = TunnelLaneChanges.Change(stands, road);
            Assert.That(back.Grows, Is.False, "nothing is dug for it");
            Assert.That(back.Keep.Kept, Is.False, "and the bores are the ones its lanes need again");

            // A path's own underpass holds no road: refused as before, whatever is kept of it.
            Assert.That(TunnelLaneChanges.Holds(path, road), Is.False);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.Road, TunnelLaneChanges.Holds(path, road)), Is.Not.Null);
            // And a vacuum tube stays a pipe of its own.
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.FootCycle, TunnelUse.VacuumTube, true), Is.Not.Null);
        }

        [Test]
        public void AVacuumTubeStaysOne()
        {
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.VacuumTube, TunnelUse.HighSpeed), Is.Not.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.MainLine, TunnelUse.VacuumTube), Is.Not.Null);
        }

        [Test]
        public void OtherChangesOfUseAreForTheRulesToPrice()
        {
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.Road, TunnelUse.Tram), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.Tram, TunnelUse.Road), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.BusRoad, TunnelUse.Road), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.Road, TunnelUse.BusRoad), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.MainLine, TunnelUse.Metro), Is.Null);
            Assert.That(TunnelLaneChanges.UseProblem(TunnelUse.MainLine, TunnelUse.HighSpeed), Is.Null);
        }

        // ---- price and days ---------------------------------------------------

        [Test]
        public void WideningIsPricedAsTheGroundBetweenTheBoresAtTheMethodsPrice()
        {
            TunnelSection dug = Bores(Road(2)), after = Bores(Road(4));
            long box = TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.Soil, dug, after, 300f, true, Rates);
            Assert.That(box, Is.EqualTo(TunnelSidewalkRules.WidenCents(DigMethod.CutAndCover, DigClass.Soil, dug, after, 300f, Rates)), "as the widening for sidewalks; cut and cover has no set-up");
            Assert.That(box, Is.GreaterThan(0));
            Assert.That(TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.HardRock, dug, after, 300f, true, Rates), Is.GreaterThan(box), "rock is dearer");
            Assert.That(TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.Soil, dug, after, 600f, true, Rates), Is.EqualTo(2 * box).Within(2), "by the length");

            TunnelSection round = Bores(Road(2), TunnelShape.Circular), roundWide = Bores(Road(4), TunnelShape.Circular);
            long bored = TunnelLaneChanges.WidenCents(DigMethod.TunnelBoring, DigClass.Soil, round, roundWide, 300f, true, Rates);
            long again = TunnelLaneChanges.WidenCents(DigMethod.TunnelBoring, DigClass.Soil, round, roundWide, 300f, false, Rates);
            Assert.That(bored - again, Is.EqualTo(Rates.TunnelBoringSetupCents), "the machine and its shafts once: not while a widening is under way");
            Assert.That(again, Is.GreaterThan(0));
        }

        [Test]
        public void NothingIsPricedWhereNothingGrows()
        {
            TunnelSection dug = Bores(Road(4), TunnelShape.Circular), needed = Bores(Road(2), TunnelShape.Circular);
            Assert.That(TunnelLaneChanges.WidenCents(DigMethod.TunnelBoring, DigClass.Soil, dug, TunnelLaneChanges.Cover(dug, needed), 300f, true, Rates), Is.EqualTo(0), "no set-up for no works");
            Assert.That(TunnelLaneChanges.WidenCents(DigMethod.TunnelBoring, DigClass.Soil, dug, dug, 300f, true, Rates), Is.EqualTo(0));
        }

        [Test]
        public void TheWorksTakeDaysByTheLengthAndTheMethod()
        {
            Assert.That(TunnelLaneChanges.Days(Rules, DigMethod.CutAndCover, DigClass.Soil, true, false, 300f, false, true, Rates),
                Is.EqualTo(TunnelSidewalkRules.WidenDays(DigMethod.CutAndCover, DigClass.Soil, 300f, false, Rates)), "as the widening for sidewalks");
            Assert.That(TunnelLaneChanges.Days(Rules, DigMethod.CutAndCover, DigClass.Soil, true, false, 300f, true, true, Rates),
                Is.GreaterThan(TunnelLaneChanges.Days(Rules, DigMethod.CutAndCover, DigClass.Soil, true, false, 300f, false, true, Rates)), "longer with half of it open");
            int first = TunnelLaneChanges.Days(Rules, DigMethod.TunnelBoring, DigClass.Soil, true, false, 1200f, false, true, Rates);
            int next = TunnelLaneChanges.Days(Rules, DigMethod.TunnelBoring, DigClass.Soil, true, false, 1200f, false, false, Rates);
            Assert.That(first - next, Is.EqualTo(Rates.TunnelBoringSetupDays), "set up once");
            Assert.That(next, Is.GreaterThan(0));
        }

        [Test]
        public void NewEquipmentAloneTakesAsLongAsARenewal()
        {
            Assert.That(TunnelLaneChanges.Days(Rules, DigMethod.CutAndCover, DigClass.Soil, false, true, 2000f, false, true, Rates), Is.EqualTo(TunnelRenewal.Days(Rules, 2000f, false)));
            Assert.That(TunnelLaneChanges.Days(Rules, DigMethod.CutAndCover, DigClass.Soil, false, false, 2000f, false, true, Rates), Is.EqualTo(0), "nothing to do");
            int both = TunnelLaneChanges.Days(Rules, DigMethod.CutAndCover, DigClass.Soil, true, true, 2000f, false, true, Rates);
            Assert.That(both, Is.EqualTo(Math.Max(TunnelRenewal.Days(Rules, 2000f, false), TunnelSidewalkRules.WidenDays(DigMethod.CutAndCover, DigClass.Soil, 2000f, false, Rates))), "the longer of the two");
        }

        // ---- a tunnel that stays as it was dug before every strip counted (#1744) ----

        /// <summary>A road by today's rule: all it carries between its outermost lanes, and each sidewalk with the strips between it and the lanes.</summary>
        static RoadTunnelNeeds Carrying(int lanes, float width, float carried, float left, float right) =>
            new RoadTunnelNeeds { Lanes = lanes, LaneWidth = width, Clearance = 4.7f, Divided = lanes >= 4, WalkLeft = left, WalkRight = right, Carried = carried, CarriedEachWay = carried * 0.5f };

        // A street with 2.2 m of parking between each lane and its 2.5 m sidewalk: dug for its lanes and sidewalks alone.
        static TunnelSection DugBefore => Bores(Road(2, 3.25f, 2.5f, 2.5f));
        static TunnelSection CarriedToday => Bores(Carrying(2, 3.25f, 6.5f, 4.7f, 4.7f));

        [Test]
        public void ATunnelDugBeforeHoldsTheStripsItCarries()
        {
            Assert.That(CarriedToday.InnerWidth - DugBefore.InnerWidth, Is.EqualTo(4.4f).Within(0.051f), "the parking nobody paid a bore for");

            // The parking becomes trees: nothing of the bore changes, and the tunnel stays as it was dug.
            TunnelBoreChange same = TunnelLaneChanges.ChangePinned(DugBefore, CarriedToday, CarriedToday, DugBefore);
            Assert.That(same.Grows, Is.False);
            Assert.That(TunnelLaneChanges.Same(same.After, DugBefore), Is.True);
            Assert.That(same.Keep.Pinned, Is.True, "still measured by the rule of then");
            Assert.That(same.Keep.Kept, Is.False, "its bores are what that rule gives its lanes");
            Assert.That(TunnelLaneChanges.Kind(same, CarriedToday, 0), Is.EqualTo(TunnelLaneChangeKind.Same));
        }

        [Test]
        public void NarrowerLanesLeaveATunnelDugBeforeAsItIs()
        {
            TunnelSection needed = Bores(Carrying(2, 3f, 6f, 4.7f, 4.7f)), asBefore = Bores(Road(2, 3f, 2.5f, 2.5f));
            TunnelBoreChange change = TunnelLaneChanges.ChangePinned(DugBefore, CarriedToday, needed, asBefore);
            Assert.That(change.Grows, Is.False, "though today's rule would give these lanes more than the bore that is dug");
            Assert.That(needed.InnerWidth, Is.GreaterThan(DugBefore.InnerWidth + 3f));
            Assert.That(TunnelLaneChanges.Kind(change, needed, 0), Is.EqualTo(TunnelLaneChangeKind.Fits));
            Assert.That(TunnelLaneChanges.Same(change.After, DugBefore), Is.True, "the bore stays as dug");
            Assert.That(change.Keep.Pinned, Is.True);
            Assert.That(change.Keep.Kept, Is.True, "more than the rule of then gives the narrower lanes: remembered");
            Assert.That(change.Keep.InnerWidth, Is.EqualTo(DugBefore.InnerWidth));
            Assert.That(TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.Soil, DugBefore, change.After, 300f, true, Rates), Is.EqualTo(0), "nothing is billed");
        }

        [Test]
        public void MoreThanATunnelDugBeforeHoldsIsWorksFromTheBoreAsDug()
        {
            // A cycle lane each way beside the parking: 3 m more than it carries.
            TunnelSection needed = Bores(Carrying(2, 3.25f, 13.9f, 2.5f, 2.5f));
            TunnelBoreChange change = TunnelLaneChanges.ChangePinned(DugBefore, CarriedToday, needed, DugBefore);
            Assert.That(change.Grows, Is.True);
            Assert.That(TunnelLaneChanges.Kind(change, needed, 0), Is.EqualTo(TunnelLaneChangeKind.Works));
            Assert.That(TunnelLaneChanges.Same(change.After, needed), Is.True, "as wide as today's rule gives the new lanes");
            Assert.That(change.Keep.Pinned, Is.False, "from now on as any other tunnel");
            Assert.That(change.Keep.Kept, Is.False);
            long fromDug = TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.Soil, DugBefore, change.After, 300f, false, Rates);
            long fromCarried = TunnelLaneChanges.WidenCents(DigMethod.CutAndCover, DigClass.Soil, CarriedToday, change.After, 300f, false, Rates);
            Assert.That(fromDug, Is.GreaterThan(fromCarried), "the works start at the bore that is dug, not at the one today's rule would have dug");
        }

        [Test]
        public void LanesWhereATunnelDugBeforeHadOtherStripsAreWorks()
        {
            // The parking becomes two more traffic lanes: no wider across, but the rule of then gave four lanes a wider bore.
            TunnelSection dug = Bores(Road(2, 3.25f, 2.5f, 2.5f)), carried = Bores(Carrying(2, 3.25f, 6.5f, 5.25f, 5.25f));
            TunnelSection needed = Bores(Carrying(4, 3f, 12f, 2.5f, 2.5f)), asBefore = Bores(Road(4, 3f, 2.5f, 2.5f));
            Assert.That(TunnelLaneChanges.Holds(carried, needed), Is.True, "they fit where the parking was");
            TunnelBoreChange change = TunnelLaneChanges.ChangePinned(dug, carried, needed, asBefore);
            Assert.That(change.Grows, Is.True);
            Assert.That(TunnelLaneChanges.Holds(change.After, needed), Is.True);
            Assert.That(change.Keep.Pinned, Is.False);
        }

        [Test]
        public void ATunnelDugBeforeWhoseBoresHoldItsLanesByTodaysRuleIsAsAnyOther()
        {
            // No strips between its lanes and sidewalks: both rules give it the same bore.
            TunnelSection dug = Bores(Road(2, 3.5f, 2.5f, 2.5f)), carried = Bores(Carrying(2, 3.5f, 7f, 2.5f, 2.5f));
            Assert.That(TunnelLaneChanges.Same(dug, carried), Is.True);
            TunnelSection needed = Bores(Carrying(2, 3f, 6f, 2.5f, 2.5f));
            TunnelBoreChange narrower = TunnelLaneChanges.ChangePinned(dug, carried, needed, Bores(Road(2, 3f, 2.5f, 2.5f)));
            Assert.That(narrower.Grows, Is.False);
            Assert.That(narrower.Keep.Pinned, Is.False);
            Assert.That(narrower.Keep.Kept, Is.True, "the bores stay as dug, as in any tunnel");
            Assert.That(narrower.Keep.InnerWidth, Is.EqualTo(dug.InnerWidth));
        }

        [Test]
        public void ATunnelKeepsTheVeryRuleItWasDugBy()
        {
            // Lanes made narrower in a tunnel from between the two changes of the rules: the same mark, not the older one.
            TunnelSection needed = Bores(Carrying(2, 3f, 6f, 4.7f, 4.7f)), asBefore = Bores(Road(2, 3f, 2.5f, 2.5f));
            TunnelBoreChange change = TunnelLaneChanges.ChangePinned(DugBefore, CarriedToday, needed, asBefore, TunnelDugRule.BeforeLoadingGauge);
            Assert.That(change.Keep.Rule, Is.EqualTo(TunnelDugRule.BeforeLoadingGauge));
            Assert.That(TunnelLaneChanges.ChangePinned(DugBefore, CarriedToday, needed, asBefore).Keep.Rule, Is.EqualTo(TunnelDugRule.BeforeStrips));
        }

        [Test]
        public void ATunnelWithoutLayBysGetsNoneWhileNothingIsDug()
        {
            TunnelSection two = Bores(Road(2, 3.5f)), narrower = Bores(Road(2, 3f)), four = Bores(Road(4, 3.5f));
            TunnelBoreChange change = TunnelLaneChanges.ChangePinned(two, two, narrower, narrower, TunnelDugRule.BeforeLoadingGauge);
            Assert.That(change.Keep.Pinned, Is.False, "its bores hold the lanes by today's rule");
            TunnelDugBore keep = TunnelLaneChanges.Stays(change, narrower);
            Assert.That(keep.Rule, Is.EqualTo(TunnelDugRule.BeforeLoadingGauge), "but its equipment is still of then");
            Assert.That(keep.InnerWidth, Is.EqualTo(two.InnerWidth), "and the bores as dug are remembered");

            change = TunnelLaneChanges.ChangePinned(two, two, four, four, TunnelDugRule.BeforeLoadingGauge);
            Assert.That(change.Grows, Is.True);
            Assert.That(TunnelLaneChanges.Stays(change, four).Pinned, Is.False, "works make it a tunnel like any other");
        }

        [Test]
        public void AChangeInATunnelOfTodaysRuleIsToldAsBefore()
        {
            TunnelSection two = Bores(Road(2)), four = Bores(Road(4));
            foreach ((TunnelSection dug, TunnelSection needed) in new[] { (two, two), (four, two), (two, four) })
            {
                TunnelBoreChange change = TunnelLaneChanges.Change(dug, needed);
                TunnelSection after = TunnelLaneChanges.Cover(dug, needed);
                Assert.That(TunnelLaneChanges.Same(change.After, after), Is.True);
                Assert.That(TunnelLaneChanges.Same(change.Held, dug), Is.True);
                Assert.That(change.Keep.Pinned, Is.False);
                Assert.That(change.Keep.Kept, Is.EqualTo(TunnelLaneChanges.Kept(after, needed).Kept));
                Assert.That(TunnelLaneChanges.Kind(change, needed, 0), Is.EqualTo(TunnelLaneChanges.Kind(dug, needed, after, 0)));
                Assert.That(TunnelLaneChanges.Kind(change, needed, 1), Is.EqualTo(TunnelLaneChangeKind.Works));
            }
        }
    }
}
