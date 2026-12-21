using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>-osroadside and -osrailside (#1238 phase 4.2): the sides a game started from the command line keeps to.</summary>
    public class TrafficSideSwitchesTests
    {
        [Test]
        public void RoadSideLeftPutsTheRoadAndTheStreetRailwaysOnTheLeft()
        {
            TrafficSides sides = TrafficSides.Default;
            Assert.That(TrafficSideSwitches.TryApply("left", null, ref sides, out string error), Is.True);
            Assert.That(error, Is.Null);
            Assert.That(sides.Road, Is.EqualTo(TrafficSide.Left));
            Assert.That(sides.Tram, Is.EqualTo(TrafficSide.Left));
            Assert.That(sides.LightRail, Is.EqualTo(TrafficSide.Left));
            Assert.That(sides.Metro, Is.EqualTo(TrafficSide.Left));
            Assert.That(sides.HeavyRail, Is.EqualTo(TrafficSides.Default.HeavyRail), "heavy rail keeps its own");
        }

        [Test]
        public void RailSideSetsHeavyRailAlone()
        {
            TrafficSides sides = TrafficSides.Default;
            Assert.That(TrafficSideSwitches.TryApply(null, " Right ", ref sides, out _), Is.True);
            Assert.That(sides.HeavyRail, Is.EqualTo(TrafficSide.Right));
            Assert.That(sides.Road, Is.EqualTo(TrafficSide.Right));
        }

        [Test]
        public void NeitherSwitchChangesNothing()
        {
            TrafficSides sides = TrafficSides.Default;
            Assert.That(TrafficSideSwitches.TryApply(null, null, ref sides, out _), Is.True);
            Assert.That(sides, Is.EqualTo(TrafficSides.Default));
        }

        [Test]
        public void AnUnknownSideIsRefusedAndChangesNothing()
        {
            TrafficSides sides = TrafficSides.Default;
            Assert.That(TrafficSideSwitches.TryApply("left", "centre", ref sides, out string error), Is.False);
            Assert.That(error, Does.Contain("-osrailside"));
            Assert.That(sides, Is.EqualTo(TrafficSides.Default), "not half applied");
            Assert.That(TrafficSideSwitches.TryApply("lhs", null, ref sides, out error), Is.False);
            Assert.That(error, Does.Contain("-osroadside"));
            Assert.That(TrafficSideSwitches.TryApply("", null, ref sides, out _), Is.False, "an empty value");
        }

        [Test]
        public void TheLogLineNamesEverySide()
        {
            TrafficSides sides = TrafficSides.Default;
            TrafficSideSwitches.TryApply("left", "left", ref sides, out _);
            Assert.That(TrafficSideSwitches.Describe(sides), Is.EqualTo("road left, heavy rail left, light rail left, tram left, metro left"));
            Assert.That(TrafficSideSwitches.Describe(TrafficSides.Default), Is.EqualTo("road right, heavy rail left, light rail right, tram right, metro right"));
        }
    }
}
