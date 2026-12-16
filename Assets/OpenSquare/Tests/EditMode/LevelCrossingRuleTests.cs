using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Which roads may meet a railway or tram track on the level (#1140): a motorway
    /// or an expressway never does, whatever the track; a street still may cross a
    /// railway that allows level crossings.
    /// </summary>
    public class LevelCrossingRuleTests
    {
        static CrossSection Road(string id, RoadClass roadClass, bool median = false)
        {
            var lanes = new List<LaneSpec>
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f),
            };
            if (median) lanes.Add(new LaneSpec(LaneType.Median, LaneDirection.Both, 2f));
            lanes.Add(new LaneSpec(LaneType.Driving, LaneDirection.Backward, 3.5f));
            return new CrossSection(id, id, roadClass, 30f, lanes);
        }

        static CrossSection Tram() => new CrossSection("test.tram", "Tram", RoadClass.Local, 13.9f,
            new[] { new LaneSpec(LaneType.LightRail, LaneDirection.Both, 2.65f) });

        static CrossSection Railway(RailKind kind, Electrification electrification) =>
            RailSections.FromRail(RailPresets.BuiltIn(RailRules.Current).First(s => s.Kind == kind && s.Electrification == electrification));

        [SetUp]
        public void SetUp() => RailRules.Current = RailRules.Default();

        [TearDown]
        public void TearDown() => RailRules.Current = null;

        [Test]
        public void AMotorwayNeverCrossesARailwayOnTheLevel()
        {
            CrossSection motorway = Road("test.motorway", RoadClass.Motorway);
            CrossSection commuter = Railway(RailKind.Commuter, Electrification.Overhead);
            Assert.That(RailSections.LevelCrossingForbidden(motorway, commuter), Is.True, "a railway that allows level crossings, but not a motorway");
            Assert.That(RailSections.LevelCrossingForbidden(commuter, motorway), Is.True, "the same, the other way round: a railway drawn across it");
            Assert.That(RailSections.GradeSeparatedRoadForbids(motorway, commuter), Is.True, "the reason the tool gives");
            Assert.That(RailSections.GradeSeparatedRoadForbids(commuter, motorway), Is.True);
        }

        [Test]
        public void AMotorwayNeverCrossesATramTrackOnTheLevel()
        {
            CrossSection motorway = Road("test.motorway", RoadClass.Motorway);
            CrossSection tram = Tram();
            Assert.That(RailSections.LevelCrossingForbidden(motorway, tram), Is.True);
            Assert.That(RailSections.LevelCrossingForbidden(tram, motorway), Is.True);
            Assert.That(RailSections.GradeSeparatedRoadForbids(motorway, tram), Is.True);
        }

        [Test]
        public void AMotorwayIsRefusedAcrossAStreetWithTramTrackInIt()
        {
            CrossSection motorway = Road("test.motorway", RoadClass.Motorway);
            var avenue = new CrossSection("test.avenue", "Avenue", RoadClass.Arterial, 13.9f, new[]
            {
                new LaneSpec(LaneType.Driving, LaneDirection.Both, 3.5f),
                new LaneSpec(LaneType.LightRail, LaneDirection.Both, 2.65f),
            });
            Assert.That(avenue.Network, Is.EqualTo(TrackNetwork.Road), "a street with tram track in it is a road");
            Assert.That(RailSections.LevelCrossingForbidden(motorway, avenue), Is.True, "the tram track in the street crosses the motorway");
        }

        [Test]
        public void AnExpresswayWithAMedianNeverCrossesARailwayOnTheLevel()
        {
            CrossSection expressway = Road("test.expressway", RoadClass.Trunk, median: true);
            CrossSection commuter = Railway(RailKind.Commuter, Electrification.Overhead);
            Assert.That(RailSections.LevelCrossingForbidden(expressway, commuter), Is.True);
            Assert.That(RailSections.LevelCrossingForbidden(expressway, Tram()), Is.True);
        }

        [Test]
        public void AnOrdinaryTrunkRoadWithoutAMedianStillMayCross()
        {
            CrossSection trunk = Road("test.trunk", RoadClass.Trunk);
            CrossSection commuter = Railway(RailKind.Commuter, Electrification.Overhead);
            Assert.That(RailSections.LevelCrossingForbidden(trunk, commuter), Is.False, "no median, so not an expressway");
            Assert.That(RailSections.GradeSeparatedRoadForbids(trunk, commuter), Is.False);
        }

        [Test]
        public void ALocalStreetAcrossARailwayIsStillAllowed()
        {
            CrossSection street = Road("test.street", RoadClass.Local);
            CrossSection commuter = Railway(RailKind.Commuter, Electrification.Overhead);
            Assert.That(RailSections.LevelCrossingForbidden(street, commuter), Is.False, "a railway that allows level crossings");
            Assert.That(RailSections.LevelCrossingForbidden(commuter, street), Is.False);
            Assert.That(RailSections.GradeSeparatedRoadForbids(street, commuter), Is.False);
        }

        [Test]
        public void ALocalStreetAcrossATramTrackIsStillAllowed()
        {
            CrossSection street = Road("test.street", RoadClass.Local);
            Assert.That(RailSections.LevelCrossingForbidden(street, Tram()), Is.False);
            Assert.That(RailSections.GradeSeparatedRoadForbids(street, Tram()), Is.False);
        }

        [Test]
        public void ARoadWithoutTrackIsNotRefusedAndTheMetroRuleIsUnchanged()
        {
            CrossSection motorway = Road("test.motorway", RoadClass.Motorway);
            CrossSection street = Road("test.street", RoadClass.Local);
            Assert.That(RailSections.LevelCrossingForbidden(motorway, street), Is.False, "two roads are not refused by this rule");
            Assert.That(RailSections.LevelCrossingForbidden(street, null), Is.False);
            Assert.That(RailSections.LevelCrossingForbidden(street, Railway(RailKind.Metro, Electrification.None)), Is.True, "metros, as before");
            Assert.That(RailSections.GradeSeparatedRoadForbids(street, Railway(RailKind.Metro, Electrification.None)), Is.False, "the reason stays the railway's");
        }

        [Test]
        public void AFootpathCrossesThirdRailOnlyWhereTheRegionAllowsIt()
        {
            // #1150: the conductor rail is gapped where a path crosses; roads never cross it.
            var footpath = new CrossSection("test.footpath", "Footpath", RoadClass.Footway, 1.7f, new[]
            {
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 1.2f), new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 1.2f),
            });
            CrossSection street = Road("test.street", RoadClass.Local);
            CrossSection third = Railway(RailKind.Commuter, Electrification.ThirdRail);
            Assert.That(RailSections.IsFootway(footpath), Is.True);
            Assert.That(RailSections.IsFootway(street), Is.False);
            Assert.That(RailSections.LevelCrossingForbidden(footpath, third), Is.True, "off by default");

            RailRules.Current.Kind(RailKind.Commuter).ThirdRailFootCrossings = true;
            Assert.That(RailSections.LevelCrossingForbidden(footpath, third), Is.False, "the region's rules allow it");
            Assert.That(RailSections.LevelCrossingForbidden(third, footpath), Is.False);
            Assert.That(RailSections.LevelCrossingForbidden(street, third), Is.True, "a road still may not");
            Assert.That(RailSections.LevelCrossingForbidden(footpath, Railway(RailKind.Metro, Electrification.ThirdRail)), Is.True, "nor a path a metro");
        }
    }
}
