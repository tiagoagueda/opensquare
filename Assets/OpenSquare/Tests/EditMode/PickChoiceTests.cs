using System;
using NUnit.Framework;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.Tests
{
    /// <summary>The pick key's choice between what is under the cursor (issue #694).</summary>
    public class PickChoiceTests
    {
        [Test]
        public void PointThingsWinOverLinesRoadsAndZones()
        {
            var under = new[]
            {
                new PickCandidate(PickKind.Zone, 0f), new PickCandidate(PickKind.Road, 0.2f),
                new PickCandidate(PickKind.UtilityLine, 2f), new PickCandidate(PickKind.Prop, 1.4f),
            };
            Assert.That(PickChoice.Choose(under), Is.EqualTo(3));
            Assert.That(PickChoice.Choose(new[] { under[0], under[1] }), Is.EqualTo(1));
            Assert.That(PickChoice.Choose(new[] { under[0] }), Is.EqualTo(0));

            // #828: a stop by its road and a dam over its river win over the road and the line.
            var stop = new[] { under[1], under[2], new PickCandidate(PickKind.TransportFacility, 0f), new PickCandidate(PickKind.Dam, 0f) };
            Assert.That(PickChoice.Choose(stop), Is.EqualTo(2));
            Assert.That(PickChoice.Choose(new[] { under[1], under[2], stop[3] }), Is.EqualTo(2));
        }

        [Test]
        public void BalloonFieldsAndMallsWinOverTheRoadAndTheLineButNotOverAProp()
        {
            var road = new PickCandidate(PickKind.Road, 0f);
            var line = new PickCandidate(PickKind.UtilityLine, 1f);
            Assert.That(PickChoice.Choose(new[] { road, line, new PickCandidate(PickKind.AirTourSite, 3f) }), Is.EqualTo(2));
            Assert.That(PickChoice.Choose(new[] { road, new PickCandidate(PickKind.UndergroundMall, 0f) }), Is.EqualTo(1));
            Assert.That(PickChoice.Choose(new[] { new PickCandidate(PickKind.UndergroundMall, 0f), new PickCandidate(PickKind.Prop, 1f) }), Is.EqualTo(1));
        }

        [Test]
        public void FerriesCableCarsAndSkiRunsWinOverTheRoadAndTheLineButNotOverAMall()
        {
            var road = new PickCandidate(PickKind.Road, 0f);
            var line = new PickCandidate(PickKind.UtilityLine, 1f);
            foreach (PickKind kind in new[] { PickKind.FerryLine, PickKind.CableCarLine, PickKind.SkiRun })
            {
                Assert.That(PickChoice.Choose(new[] { road, line, new PickCandidate(kind, 2f) }), Is.EqualTo(2), kind.ToString());
                Assert.That(PickChoice.Choose(new[] { new PickCandidate(kind, 0f), new PickCandidate(PickKind.UndergroundMall, 5f) }), Is.EqualTo(1), kind.ToString());
            }
        }

        [Test]
        public void SnowGunsWinOverTheRunTheRoadAndTheLineButNotOverAMall()
        {
            var road = new PickCandidate(PickKind.Road, 0f);
            var run = new PickCandidate(PickKind.SkiRun, 1f);
            var gun = new PickCandidate(PickKind.SnowGun, 0f);
            Assert.That(PickChoice.Choose(new[] { road, run, gun }), Is.EqualTo(2));
            Assert.That(PickChoice.Choose(new[] { gun, new PickCandidate(PickKind.UndergroundMall, 4f) }), Is.EqualTo(1));
        }

        [Test]
        public void TransitLinesWinOverTheRoadAndTheUtilityLineButNotOverARun()
        {
            var road = new PickCandidate(PickKind.Road, 0f);
            var pipe = new PickCandidate(PickKind.UtilityLine, 0f);
            var bus = new PickCandidate(PickKind.TransitLine, 2.5f);
            Assert.That(PickChoice.Choose(new[] { road, pipe, bus }), Is.EqualTo(2));
            Assert.That(PickChoice.Choose(new[] { bus, new PickCandidate(PickKind.SkiRun, 3f) }), Is.EqualTo(1));
            Assert.That(PickChoice.Choose(new[] { bus, new PickCandidate(PickKind.Zone, 0f) }), Is.EqualTo(0));
            Assert.That(PickChoice.Choose(new[] { bus, new PickCandidate(PickKind.TransitLine, 0.4f) }), Is.EqualTo(1), "of two lines the nearer");
        }

        [Test]
        public void OfOneKindTheNearestWins()
        {
            var props = new[] { new PickCandidate(PickKind.Prop, 1.2f), new PickCandidate(PickKind.Prop, 0.3f), new PickCandidate(PickKind.Prop, 0.9f) };
            Assert.That(PickChoice.Choose(props), Is.EqualTo(1));
            Assert.That(PickChoice.Choose(Array.Empty<PickCandidate>()), Is.EqualTo(-1));
            Assert.That(PickChoice.Choose(null), Is.EqualTo(-1));
        }

        [Test]
        public void EverySpanTypeHasItsBridgeChoice()
        {
            foreach (BridgeType type in (BridgeType[])Enum.GetValues(typeof(BridgeType)))
            {
                Assert.That(PickChoice.StyleOf(type).ToString(), Is.EqualTo(type.ToString()));
            }
        }
    }
}
