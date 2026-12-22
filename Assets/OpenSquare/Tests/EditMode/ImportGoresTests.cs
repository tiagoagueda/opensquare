using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>The city import's rules at a gore (#1245), without Unity: a free end re-planned from a joined end, and a node left one-sided.</summary>
    public class ImportGoresTests
    {
        [Test]
        public void AFreeEndKeepsItsPlannedHeightWithinItsGrade()
        {
            // A link of 40 m at 7 % (95 % of it): 2.66 m either way of the joined end.
            Assert.That(ImportGores.FreeEndHeight(10f, 11f, 40f, 0.07f, 0.95f), Is.EqualTo(11f).Within(1e-4f));
            Assert.That(ImportGores.FreeEndHeight(10f, 9f, 40f, 0.07f, 0.95f), Is.EqualTo(9f).Within(1e-4f));
        }

        [Test]
        public void AFreeEndTooFarFromItsPlannedHeightStopsWhereItsGradeReaches()
        {
            float reach = 0.07f * 0.95f * 40f;
            Assert.That(ImportGores.FreeEndHeight(6f, 0f, 40f, 0.07f, 0.95f), Is.EqualTo(6f - reach).Within(1e-4f), "coming down");
            Assert.That(ImportGores.FreeEndHeight(0f, 6f, 40f, 0.07f, 0.95f), Is.EqualTo(reach).Within(1e-4f), "climbing");
            Assert.That(ImportGores.FreeEndHeight(5f, 0f, 0f, 0.07f, 0.95f), Is.EqualTo(5f), "no length: the joined end's height");
        }

        [Test]
        public void AStraightGradeIsWithinItsLimitUpToTheEditorsSlack()
        {
            Assert.That(ImportGores.WithinGrade(0f, 2.8f, 40f, 0.07f), Is.True, "7 %");
            Assert.That(ImportGores.WithinGrade(6f, 0f, 40f, 0.07f), Is.False, "a link climbing 6 m over 40 m is 15 %");
            Assert.That(ImportGores.WithinGrade(0f, 0f, 0f, 0.07f), Is.False, "no length");
        }

        static GoreArm In => new GoreArm(true, true, true);
        static GoreArm Out => new GoreArm(true, true, false);
        static GoreArm TwoWay => new GoreArm(true, false, false);
        static GoreArm Path => new GoreArm(false, false, false);

        [Test]
        public void AGoreWithBothSidesIsThrough()
        {
            Assert.That(ImportGores.Sides(new List<GoreArm> { In, Out, Out }), Is.EqualTo(GoreSides.Through), "a diverge");
            Assert.That(ImportGores.Sides(new List<GoreArm> { In, In, Out }), Is.EqualTo(GoreSides.Through), "a merge");
            Assert.That(ImportGores.Sides(new List<GoreArm> { In, Out }), Is.EqualTo(GoreSides.Through), "a road going on");
        }

        [Test]
        public void AGoreMissingItsRoadOnOrInIsOneSided()
        {
            Assert.That(ImportGores.Sides(new List<GoreArm> { In, In }), Is.EqualTo(GoreSides.OnlyArriving), "a merge whose road on was refused");
            Assert.That(ImportGores.Sides(new List<GoreArm> { Out, Out }), Is.EqualTo(GoreSides.OnlyLeaving), "a diverge whose road in was refused");
            Assert.That(ImportGores.Sides(new List<GoreArm> { Out, Out, Path }), Is.EqualTo(GoreSides.OnlyLeaving), "a footpath is no car arm");
        }

        [Test]
        public void AnEndOrATwoWayArmIsNoOneSidedGore()
        {
            Assert.That(ImportGores.Sides(new List<GoreArm> { In }), Is.EqualTo(GoreSides.Through), "a dead end");
            Assert.That(ImportGores.Sides(new List<GoreArm> { In, In, TwoWay }), Is.EqualTo(GoreSides.Through), "a two-way road goes on");
            Assert.That(ImportGores.Sides(new List<GoreArm>()), Is.EqualTo(GoreSides.Through));
        }
    }
}
