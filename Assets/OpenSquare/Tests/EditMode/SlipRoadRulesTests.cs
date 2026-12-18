using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Slip roads keep being slip roads (issue #1244): an OSM <c>*_link</c> way is read as one, and a link climbs to
    /// its own grade, is designed for its own speed and lies below its carriageway. Free of Unity.
    /// </summary>
    public class SlipRoadRulesTests
    {
        [TearDown]
        public void TearDown()
        {
            RoadEngineering.Reset();
            RoadEngineering.SetLinkGrades(null);
            RoadCurves.Reset();
            RoadCurves.SetLinks(null);
        }

        static OsmStreetProfile Way(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        [Test]
        public void ALinkTagIsALinkOfItsRoadsClass()
        {
            OsmStreetProfile ramp = Way("highway", "motorway_link", "oneway", "yes", "lanes", "1");
            Assert.That(ramp.Link, Is.True);
            Assert.That(ramp.Class, Is.EqualTo(RoadClass.Motorway), "it keeps its road's class");
            Assert.That(Way("highway", "trunk_link", "oneway", "yes").Link, Is.True);
            Assert.That(Way("highway", "primary_link").Link, Is.True);
            Assert.That(Way("highway", "primary_link").Class, Is.EqualTo(RoadClass.Arterial));
            Assert.That(Way("highway", "motorway", "oneway", "yes", "lanes", "1").Link, Is.False);
            Assert.That(Way("highway", "residential").Link, Is.False);
        }

        [Test]
        public void ALinkAndItsRoadWithTheSameLanesAreTwoStreets()
        {
            // The import shares one cross-section between profiles of the same text: a link must not share its road's.
            OsmStreetProfile ramp = Way("highway", "motorway_link", "oneway", "yes", "lanes", "1", "maxspeed", "60");
            OsmStreetProfile road = Way("highway", "motorway", "oneway", "yes", "lanes", "1", "maxspeed", "60");
            Assert.That(ramp.ToString(), Is.Not.EqualTo(road.ToString()));
        }

        [Test]
        public void ALinkClimbsToItsOwnGradeOrItsRoadsWhereTheRulesetNamesNone()
        {
            RoadEngineering.Set(c => c == RoadClass.Motorway ? (0.04f, 5f) : c == RoadClass.Trunk ? (0.07f, 4.5f) : ((float, float)?)null);
            RoadEngineering.SetLinkGrades(c => c == RoadClass.Motorway ? 0.08f : (float?)null);
            Assert.That(RoadEngineering.MaxGrade(RoadClass.Motorway, link: false), Is.EqualTo(0.04f));
            Assert.That(RoadEngineering.MaxGrade(RoadClass.Motorway, link: true), Is.EqualTo(0.08f));
            Assert.That(RoadEngineering.MaxGrade(RoadClass.Trunk, link: true), Is.EqualTo(0.07f), "no link grade named: its road's");
            Assert.That(RoadEngineering.MaxGrade(RoadClass.Motorway), Is.EqualTo(0.04f), "the class's own is unchanged");

            RoadEngineering.SetLinkGrades(null);
            Assert.That(RoadEngineering.MaxGrade(RoadClass.Motorway, link: true), Is.EqualTo(0.04f), "no ruleset values: its road's");
        }

        [Test]
        public void ALinkLiesBelowItsCarriageway()
        {
            foreach (RoadClass c in new[] { RoadClass.Motorway, RoadClass.Trunk, RoadClass.Arterial, RoadClass.Collector })
            {
                for (int linkLanes = 1; linkLanes <= 4; linkLanes++)
                {
                    for (int roadLanes = 1; roadLanes <= 8; roadLanes++)
                    {
                        Assert.That(RoadSurfaceOrder.Rank(c, linkLanes, link: true), Is.LessThan(RoadSurfaceOrder.Rank(c, roadLanes)),
                            $"{c} link of {linkLanes} lanes under its road of {roadLanes}");
                    }
                }
            }

            Assert.That(RoadSurfaceOrder.Rank(RoadClass.Motorway, 2, link: true), Is.GreaterThanOrEqualTo(RoadSurfaceOrder.Rank(RoadClass.Local, 2)), "still over a side street");
            Assert.That(RoadSurfaceOrder.Rank(RoadClass.Local, 2, link: true), Is.EqualTo(0), "never below the ground's rank");
            Assert.That(RoadSurfaceOrder.Rank(RoadClass.Motorway, 3), Is.EqualTo(RoadSurfaceOrder.Rank(RoadClass.Motorway, 3, link: false)), "a road that is no link ranks as before");
            float gap = RoadSurfaceOrder.Bias(RoadSurfaceOrder.Rank(RoadClass.Motorway, 2)) - RoadSurfaceOrder.Bias(RoadSurfaceOrder.Rank(RoadClass.Motorway, 1, link: true));
            Assert.That(gap, Is.GreaterThan(RoadSurfaceOrder.MarkingLift), "the link's lines do not show through the carriageway");
        }

        [Test]
        public void ALinkIsDesignedForItsOwnSpeed()
        {
            RoadCurves.Set(c => c == RoadClass.Motorway ? (120f, 700f, true) : ((float, float, bool)?)null);
            Assert.That(RoadCurves.LinkDesignSpeedKmh(RoadClass.Motorway), Is.EqualTo(RoadCurves.DefaultLinkDesignSpeedKmh), "no ruleset value: the game's link speed");
            Assert.That(RoadCurves.LinkDesignSpeedKmh(RoadClass.Local), Is.EqualTo(RoadCurves.DesignSpeedKmh(RoadClass.Local)), "never above its class's");
            Assert.That(RoadCurves.LinkMinRadius(RoadClass.Motorway), Is.EqualTo(RoadCurves.RadiusFor(60f)).Within(0.01f));

            RoadCurves.SetLinks(c => c == RoadClass.Motorway ? (60f, 130f) : c == RoadClass.Trunk ? (50f, 0f) : ((float, float)?)null);
            Assert.That(RoadCurves.DesignSpeedKmh(RoadClass.Motorway, link: true), Is.EqualTo(60f));
            Assert.That(RoadCurves.MinRadius(RoadClass.Motorway, link: true), Is.EqualTo(130f));
            Assert.That(RoadCurves.MinRadius(RoadClass.Trunk, link: true), Is.EqualTo(RoadCurves.RadiusFor(50f)).Within(0.01f), "no radius given: the standard one");

            // A 150 m loop: refused on the motorway, built on its slip road, and driven at the link's limit.
            Assert.That(RoadCurves.Refuses(RoadClass.Motorway, 150f, 60f), Is.True, "held to the motorway's 700 m scaled to 60 km/h");
            Assert.That(RoadCurves.Refuses(RoadClass.Motorway, 150f, 60f, link: true), Is.False);
            Assert.That(RoadCurves.Refuses(RoadClass.Motorway, 100f, 60f, link: true), Is.True, "still strict, as its road");
            Assert.That(RoadCurves.AdvisedSpeedKmh(RoadClass.Motorway, 150f, 60f, link: true), Is.EqualTo(float.PositiveInfinity));
            Assert.That(RoadCurves.AdvisedSpeedKmh(RoadClass.Motorway, 150f, 60f), Is.LessThan(60f), "as a motorway it would slow");
            Assert.That(RoadCurves.MinRadius(RoadClass.Motorway, 30f, link: true), Is.EqualTo(130f / 4f).Within(0.01f), "signed slower, held to its own limit's radius");
        }
    }
}
