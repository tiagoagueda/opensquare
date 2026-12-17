using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Without Unity: where a node has no pedestrian crossing and no stop bar (#1199): across a motorway or trunk road
    /// (links included) and where two pieces of one road meet in line.
    /// </summary>
    public class CrossingRulesTests
    {
        // Arms of a node, as the builder sees them: a class and a unit direction away from the node.
        static bool Crossing(RoadClass crossed, bool inLine, bool marked = false) => CrossingRules.CrossingAllowed(crossed, inLine, marked);

        static bool StopBar(RoadClass approach, bool inLine, MarkingControl control) => CrossingRules.StopBarAllowed(approach, inLine, control);

        [Test]
        public void Motorway_ThreeArmNode_HasNoCrossingAndNoStopBar()
        {
            foreach (MarkingControl control in new[] { MarkingControl.None, MarkingControl.Priority, MarkingControl.Signal, MarkingControl.AllWayStop })
            {
                Assert.That(Crossing(RoadClass.Motorway, false, true), Is.False);
                Assert.That(StopBar(RoadClass.Motorway, false, control), Is.False);
            }
        }

        [Test]
        public void Trunk_TwoArmInLineNode_HasNoCrossingAndNoStopBar()
        {
            bool inLine = CrossingRules.InLine(RoadClass.Trunk, RoadClass.Trunk, 1f, 0f, -1f, 0f, true);
            Assert.That(inLine, Is.True);
            Assert.That(Crossing(RoadClass.Trunk, inLine, true), Is.False);
            Assert.That(StopBar(RoadClass.Trunk, inLine, MarkingControl.Signal), Is.False);
        }

        [Test]
        public void Residential_TwoArmInLineNode_HasNoCrossingAndNoStopBar()
        {
            bool inLine = CrossingRules.InLine(RoadClass.Local, RoadClass.Local, 0f, 1f, 0f, -1f, true);
            Assert.That(inLine, Is.True);
            Assert.That(Crossing(RoadClass.Local, inLine), Is.False);
            Assert.That(StopBar(RoadClass.Local, inLine, MarkingControl.Priority), Is.False);
            Assert.That(StopBar(RoadClass.Local, inLine, MarkingControl.AllWayStop), Is.False);
        }

        [Test]
        public void Residential_InLineNode_KeepsACrossingThePlayerMarkedAndSignalStopBars()
        {
            Assert.That(Crossing(RoadClass.Local, true, true), Is.True);
            Assert.That(StopBar(RoadClass.Local, true, MarkingControl.Signal), Is.True);
        }

        [Test]
        public void Residential_ThreeArmNode_HasCrossingsAndStopBarsAsBefore()
        {
            // Three arms are never in line: the node is not a two-arm one.
            Assert.That(Crossing(RoadClass.Local, false), Is.True);
            Assert.That(Crossing(RoadClass.Collector, false), Is.True);
            Assert.That(StopBar(RoadClass.Local, false, MarkingControl.Signal), Is.True);
            Assert.That(StopBar(RoadClass.Local, false, MarkingControl.Priority), Is.True);
        }

        [Test]
        public void TrunkMeetingResidentialStreet_CrossesTheStreetOnly()
        {
            Assert.That(Crossing(RoadClass.Trunk, false, true), Is.False);
            Assert.That(Crossing(RoadClass.Local, false), Is.True);
            Assert.That(StopBar(RoadClass.Trunk, false, MarkingControl.Signal), Is.False);
            Assert.That(StopBar(RoadClass.Local, false, MarkingControl.Signal), Is.True);
        }

        [Test]
        public void InLine_NeedsTheSameClassProfileAndAStraightLine()
        {
            Assert.That(CrossingRules.InLine(RoadClass.Local, RoadClass.Collector, 1f, 0f, -1f, 0f, true), Is.False, "different class");
            Assert.That(CrossingRules.InLine(RoadClass.Local, RoadClass.Local, 1f, 0f, -1f, 0f, false), Is.False, "different profile");
            Assert.That(CrossingRules.InLine(RoadClass.Local, RoadClass.Local, 1f, 0f, 0f, 1f, true), Is.False, "a right-angle bend");
            Assert.That(CrossingRules.InLine(RoadClass.Local, RoadClass.Local, 1f, 0f, -0.8f, 0.6f, true), Is.False, "a sharp bend");
            Assert.That(CrossingRules.InLine(RoadClass.Local, RoadClass.Local, 1f, 0f, -0.99f, 0.1f, true), Is.True, "a gentle bend still goes straight on");
            Assert.That(CrossingRules.InLine(RoadClass.Local, RoadClass.Local, 0f, 0f, -1f, 0f, true), Is.False, "no direction");
        }

        [Test]
        public void NoCrossing_IsTheMotorwayAndTrunkClassesOnly()
        {
            foreach (RoadClass road in new[] { RoadClass.Local, RoadClass.Collector, RoadClass.Arterial, RoadClass.Rural, RoadClass.Footway })
            {
                Assert.That(CrossingRules.NoCrossing(road), Is.False, road.ToString());
            }

            Assert.That(CrossingRules.NoCrossing(RoadClass.Motorway), Is.True);
            Assert.That(CrossingRules.NoCrossing(RoadClass.Trunk), Is.True);
        }
    }
}
