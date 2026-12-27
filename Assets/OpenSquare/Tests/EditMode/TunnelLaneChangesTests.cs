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
    }
}
