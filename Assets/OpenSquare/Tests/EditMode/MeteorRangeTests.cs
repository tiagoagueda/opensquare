using System;
using NUnit.Framework;
using OpenSquare.Core.Disasters;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The meteor's full range (issues #840 and #829): what the disaster tool shows before a strike, the tolls of a crater
    /// wider than the map, where its warning lies, and that a kind posting its own notices gets no second warning.
    /// </summary>
    public class MeteorRangeTests
    {
        [Test]
        public void ThePreviewGrowsWithSeverityUpToTheThreeKilometreBody()
        {
            MeteorPreview small = MeteorPreview.Of(0.0), middle = MeteorPreview.Of(0.5), top = MeteorPreview.Of(1.0);
            Assert.That(middle.BodyM, Is.GreaterThan(small.BodyM));
            Assert.That(top.BodyM, Is.GreaterThan(middle.BodyM));
            Assert.That(top.BodyM, Is.InRange(2_000.0, 4_000.0), "the top of the range is the 3 km body");
            Assert.That(top.CraterM, Is.GreaterThan(middle.CraterM));
            Assert.That(top.DangerRadiusM, Is.GreaterThan(middle.DangerRadiusM));
            Assert.AreEqual(0.0, small.CraterM, "a one-kilotonne body bursts in the air");
        }

        [Test]
        public void OnlyTheLargestCratersFillAMap()
        {
            Assert.IsTrue(MeteorPreview.Of(1.0).FillsMap(4_000, 4_000), "the 3 km body fills a 4 km map");
            Assert.IsTrue(MeteorPreview.Of(1.0).FillsMap(20_000, 12_000), "and a 20 by 12 km one: its crater is 29 km across");
            Assert.IsFalse(MeteorPreview.Of(1.0).FillsMap(40_000, 30_000), "but not a 50 km diagonal");
            Assert.IsFalse(MeteorPreview.Of(0.5).FillsMap(4_000, 4_000));
            Assert.IsFalse(MeteorPreview.Of(0.0).FillsMap(4_000, 4_000));
        }

        [Test]
        public void NobodyInsideTheCraterSurvives()
        {
            foreach (double severity in new[] { 0.4, 0.6, 0.8, 1.0 })
            {
                var m = new MeteorStrike { Body = MeteorKind.TypicalBody(severity) };
                if (m.Crater.None) continue;
                double r = m.Crater.RadiusM;
                foreach (double at in new[] { 0.0, r * 0.5, r * 0.99, r })
                {
                    MeteorHit hit = m.HitAt(at);
                    Assert.AreEqual(10_000, hit.DeathsPer10000, $"severity {severity} at {at:0} m");
                    Assert.AreEqual(0, hit.InjuredPer10000, "dead, not hurt");
                    Assert.AreEqual(1000, hit.SeverityPermille, "dug out");
                    Assert.IsTrue(m.InCrater(at));
                }

                Assert.IsFalse(m.InCrater(r * 1.01));
                Assert.That(m.HitAt(r * 1.2).DeathsPer10000, Is.LessThan(10_000), "outside the rim they have a chance");
            }
        }

        [Test]
        public void ACraterWiderThanTheMapLeavesNowhereToBeEvacuatedTo()
        {
            var huge = new MeteorStrike { Body = MeteorKind.TypicalBody(1.0) };
            Assert.IsTrue(huge.CoversMap(2_000, 2_000, -2_000, -2_000, 2_000, 2_000), "struck in a corner of a 4 km map");
            Assert.IsTrue(huge.CoversMap(0, 0, -10_000, -6_000, 10_000, 6_000));

            var middle = new MeteorStrike { Body = MeteorKind.TypicalBody(0.5) };
            Assert.IsFalse(middle.CoversMap(0, 0, -2_000, -2_000, 2_000, 2_000), "a city-scale crater leaves the evacuated a place to go");
            var small = new MeteorStrike { Body = MeteorKind.TypicalBody(0.0) };
            Assert.IsFalse(small.CoversMap(0, 0, -2_000, -2_000, 2_000, 2_000), "an airburst has no crater");
        }

        [Test]
        public void TheWholeRangeStaysOffered()
        {
            Assert.AreEqual(1e9, MeteorOdds.MaxKilotons);
            Assert.AreEqual(MeteorOdds.MaxKilotons, MeteorKind.KilotonsOf(1.0), MeteorOdds.MaxKilotons * 1e-9);
        }

        [Test]
        public void AWarningLiesWhereTheNoticeAndTheEvacuationDo()
        {
            var m = new MeteorStrike { Body = MeteorKind.TypicalBody(0.6), AimDx = 0.6f, AimDz = 0.8f };
            foreach (double hours in new[] { 1.0, 24.0, 300.0 })
            {
                (double x, double z, double radius) = m.WarningArea(1_000f, -500f, hours);
                (double px, double pz) = m.PredictedAt(1_000f, -500f, hours);
                Assert.AreEqual(px, x, 1e-9, "the notice's point");
                Assert.AreEqual(pz, z, 1e-9);
                double off = Math.Sqrt((x - 1_000) * (x - 1_000) + (z + 500) * (z + 500));
                Assert.That(off + m.DangerRadiusM, Is.LessThanOrEqualTo(radius), "the circle holds the whole danger zone round the true point");
                Assert.That(radius, Is.EqualTo(m.DangerRadiusM + MeteorOdds.ErrorM(hours)).Within(1e-6));
            }
        }

        [Test]
        public void ASeverityOfSixTenthsIsSeenComingSoTheCheckHasAWarning()
        {
            MeteorPreview p = MeteorPreview.Of(0.6);
            Assert.That(p.BodyM, Is.InRange(100.0, 200.0));
            Assert.That(MeteorOdds.DetectionPer10000(p.BodyM), Is.GreaterThan(9_000));
            Assert.That(new MeteorKind().LeadTimeMs(0.6), Is.GreaterThan(0), "it has a warning phase");
            Assert.AreEqual(0, new MeteorKind().LeadTimeMs(0.0), "a small one has none, so no warning ever comes");
        }

        [Test]
        public void AKindThatPostsItsOwnNoticesGetsNoSecondWarning()
        {
            int own = 0;
            foreach (DisasterKind kind in DisasterRegistry.Default.All)
            {
                if (kind.PostsOwnNotices)
                {
                    own++;
                    Assert.IsFalse(WarningNotices.SchedulerPosts(kind), kind.Id + ": no generic warning, strike or over notice");
                    foreach (string hazard in HazardKinds.All)
                    {
                        if (hazard == kind.Id) Assert.IsFalse(WarningNotices.UnwarnedPosts(hazard, kind), kind.Id + ": no generic \"No warning\"");
                    }
                }
                else
                {
                    Assert.IsTrue(WarningNotices.SchedulerPosts(kind), kind.Id + " has no notices of its own, so it gets the generic ones");
                }
            }

            Assert.That(own, Is.GreaterThanOrEqualTo(8), "tsunami, volcano, landslide, meteor and the rest post their own");
            foreach (string id in new[] { DisasterIds.Tsunami, DisasterIds.Volcano, DisasterIds.Landslide, DisasterIds.Meteor })
            {
                Assert.IsTrue(DisasterRegistry.Default.Get(id).PostsOwnNotices, id);
            }
        }

        [Test]
        public void TheWarningSystemPostsOnlyForAWarningWithNoDisasterBehindIt()
        {
            Assert.IsTrue(WarningNotices.IssuedPosts(false, 0), "a sensor's warning, no disaster");
            Assert.IsFalse(WarningNotices.IssuedPosts(true, 7), "a disaster's own notice says it");
            Assert.IsFalse(WarningNotices.IssuedPosts(false, 7), "its disaster has gone");
            Assert.IsTrue(WarningNotices.UnwarnedPosts(DisasterIds.Tornado, null), "no kind behind it: the generic one");
            Assert.IsFalse(WarningNotices.UnwarnedPosts(DisasterIds.Meteor, null), "nothing foresees a meteor");
        }
    }
}
