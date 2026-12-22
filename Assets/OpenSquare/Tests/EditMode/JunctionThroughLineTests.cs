using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Tests
{
    /// <summary>The lines of a through road across a junction, and the signs of the roads that give way (#1133, #1139), without Unity.</summary>
    public class JunctionThroughLineTests
    {
        const float Width = 3.5f;

        /// <summary>
        /// A road along the x axis meeting a junction at the origin, its strips left to right looking from Start to End
        /// (towards +x), the ends of their middles <paramref name="x"/> metres along.
        /// </summary>
        static ThroughArm Arm(bool west, RoadClass roadClass, float speed, params (LaneType type, LaneDirection direction)[] strips)
        {
            var arm = new ThroughArm { DirX = west ? -1f : 1f, DirZ = 0f, AtStart = !west, Class = roadClass, SpeedLimit = speed };
            float x = west ? -4f : 4f;
            for (int k = 0; k < strips.Length; k++)
            {
                // Left of the road's +x frame is +z.
                float z = ((strips.Length - 1) * 0.5f - k) * Width;
                arm.Strips.Add(new ArmStrip(new LaneFacts(strips[k].type, strips[k].direction, Surface.Asphalt), x, 0f, z, Width));
            }

            return arm;
        }

        static readonly (LaneType, LaneDirection) Fwd = (LaneType.Driving, LaneDirection.Forward), Back = (LaneType.Driving, LaneDirection.Backward);

        static List<ThroughLine> Lines(RoadMarkingStyle style, ThroughArm a, ThroughArm b, bool right = false, bool left = false)
        {
            var lines = new List<ThroughLine>();
            JunctionThroughLines.Lines(style, a, b, right, left, lines);
            return lines;
        }

        [Test]
        public void ATwoLaneRoadsCentreLineRunsAcrossAPlainJoint()
        {
            ThroughArm west = Arm(true, RoadClass.Local, 13.9f, Back, Fwd), east = Arm(false, RoadClass.Local, 13.9f, Back, Fwd);
            Assert.That(JunctionThroughLines.Continues(west, east), Is.True);
            List<ThroughLine> lines = Lines(RoadMarkingStyles.Vienna, west, east);
            Assert.That(lines.Count, Is.EqualTo(1));
            Assert.That(lines[0].Stroke.Dashed, Is.True);
            Assert.That(lines[0].AX, Is.EqualTo(-4f).Within(1e-4f));
            Assert.That(lines[0].BX, Is.EqualTo(4f).Within(1e-4f));
            Assert.That(lines[0].AZ, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(lines[0].BZ, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ADoubleSolidCentreLineAndDashedLaneLinesRunOnAcrossAWideStreet()
        {
            ThroughArm west = Arm(true, RoadClass.Arterial, 13.9f, Back, Back, Fwd, Fwd), east = Arm(false, RoadClass.Arterial, 13.9f, Back, Back, Fwd, Fwd);
            List<ThroughLine> lines = Lines(RoadMarkingStyles.Vienna, west, east);
            int solid = 0, dashed = 0;
            foreach (ThroughLine line in lines)
            {
                if (line.Stroke.Dashed) dashed++;
                else solid++;
            }

            Assert.That(solid, Is.EqualTo(2), "the double centre line");
            Assert.That(dashed, Is.EqualTo(2), "a lane line each way");
        }

        [Test]
        public void TheLinesFollowTheRoadWhicheverWayItsStartLies()
        {
            // The east road drawn from the other end: its Start is away from the junction, its End at it.
            ThroughArm west = Arm(true, RoadClass.Arterial, 13.9f, Back, Back, Fwd, Fwd);
            ThroughArm east = Arm(false, RoadClass.Arterial, 13.9f, Fwd, Fwd, Back, Back);
            east.AtStart = false;
            // Its End is at the junction: its strips run left to right looking towards the junction.
            east.Strips.Clear();
            (LaneType, LaneDirection)[] reversed = { Back, Back, Fwd, Fwd };
            for (int k = 0; k < 4; k++)
            {
                float z = (k - 1.5f) * Width;
                east.Strips.Add(new ArmStrip(new LaneFacts(reversed[k].Item1, reversed[k].Item2, Surface.Asphalt), 4f, 0f, z, Width));
            }

            List<ThroughLine> lines = Lines(RoadMarkingStyles.Vienna, west, east);
            Assert.That(lines.Count, Is.EqualTo(4), "the same four lines, found where both roads have them");
        }

        [Test]
        public void ALineIsDrawnOnlyWhereBothRoadsHaveIt()
        {
            ThroughArm west = Arm(true, RoadClass.Local, 13.9f, Back, Fwd);
            ThroughArm east = Arm(false, RoadClass.Local, 30f, Back, Fwd);
            Assert.That(Lines(RoadMarkingStyles.Vienna, west, east).Count, Is.EqualTo(0), "dashed on one side, solid on the other: no line across");
        }

        [Test]
        public void ARoadWithAKerbAndParkingKeepsItsKerbsLinesOffTheJunction()
        {
            ThroughArm west = Arm(true, RoadClass.Local, 13.9f, (LaneType.Parking, LaneDirection.Forward), Back, Fwd, (LaneType.Parking, LaneDirection.Forward));
            ThroughArm east = Arm(false, RoadClass.Local, 13.9f, (LaneType.Parking, LaneDirection.Forward), Back, Fwd, (LaneType.Parking, LaneDirection.Forward));
            List<ThroughLine> lines = Lines(RoadMarkingStyles.Vienna, west, east);
            Assert.That(lines.Count, Is.EqualTo(1), "the centre line only; the parking strips end at the junction");
        }

        [Test]
        public void TheEdgeLineOfARuralRoadIsBrokenAcrossASideRoadsMouth()
        {
            ThroughArm west = Arm(true, RoadClass.Rural, 25f, Back, Fwd), east = Arm(false, RoadClass.Rural, 25f, Back, Fwd);
            // A side road leaving to -z: on the right of a driver going from west to east.
            JunctionThroughLines.SideRoads(west, new[] { (0f, -1f) }, out bool onRight, out bool onLeft);
            Assert.That(onRight, Is.True);
            Assert.That(onLeft, Is.False);

            List<ThroughLine> lines = Lines(RoadMarkingStyles.Vienna, west, east, onRight, onLeft);
            Assert.That(lines.Count, Is.EqualTo(3), "centre line and both edge lines");
            int dashedEdges = 0, solidEdges = 0;
            foreach (ThroughLine line in lines)
            {
                if (System.Math.Abs(line.AZ) < 1f) continue; // the centre line
                if (line.Stroke.Dashed)
                {
                    dashedEdges++;
                    Assert.That(line.AZ, Is.LessThan(0f), "the dashed one is on the side road's side");
                }
                else
                {
                    solidEdges++;
                }
            }

            Assert.That(dashedEdges, Is.EqualTo(1));
            Assert.That(solidEdges, Is.EqualTo(1), "the other side runs on solid");
        }

        [Test]
        public void ARegionWhoseEdgeLineStopsAtASideRoadHasNoneAcrossItsMouth()
        {
            ThroughArm west = Arm(true, RoadClass.Rural, 25f, Back, Fwd), east = Arm(false, RoadClass.Rural, 25f, Back, Fwd);
            List<ThroughLine> lines = Lines(RoadMarkingStyles.UnitedStates, west, east, right: true);
            Assert.That(lines.Count, Is.EqualTo(2), "centre line and the far edge line");
            Assert.That(lines.TrueForAll(l => l.AZ > -1f), Is.True, "none on the side road's side");
        }

        [Test]
        public void TheCentreLineThroughAJunctionTakesTheRegionsColour()
        {
            ThroughArm west = Arm(true, RoadClass.Local, 11f, Back, Fwd), east = Arm(false, RoadClass.Local, 11f, Back, Fwd);
            Assert.That(Lines(RoadMarkingStyles.UnitedStates, west, east)[0].Stroke.Colour, Is.EqualTo(MarkingColour.Yellow));
        }

        [Test]
        public void OnlyRoadsInLineAreOne()
        {
            ThroughArm west = Arm(true, RoadClass.Local, 13.9f, Back, Fwd);
            ThroughArm east = Arm(false, RoadClass.Local, 13.9f, Back, Fwd);
            Assert.That(JunctionThroughLines.Continues(west, east), Is.True);
            east.DirX = 0.5f;
            east.DirZ = 0.866f;
            Assert.That(JunctionThroughLines.Continues(west, east), Is.False, "a bend of 60 degrees is not a through road");
            east.DirX = 0.98f;
            east.DirZ = 0.199f;
            Assert.That(JunctionThroughLines.Continues(west, east), Is.True, "11 degrees off straight still is");
        }

        [Test]
        public void ThroughLinesAreOnlyForJointsAndMainRoadsThatStopForNothing()
        {
            const MarkingApproach Major = MarkingApproach.Major, Yield = MarkingApproach.Yield;
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.None, 2, 2, Major, Major), Is.True, "a joint of two roads");
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.None, 4, 4, Major, Major), Is.False, "an uncontrolled crossing has no through road");
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.Priority, 3, 2, Major, Major), Is.True, "the main road of a T");
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.Priority, 3, 2, Major, Yield), Is.False, "the side road");
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.Priority, 4, 4, Major, Major), Is.False, "every road of equal rank: none leads");
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.Signal, 4, 4, Major, Major), Is.False, "signals have stop lines");
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.AllWayStop, 4, 4, Major, Major), Is.False);
            Assert.That(JunctionThroughLines.IsThrough(MarkingControl.Roundabout, 4, 3, Major, Major), Is.False);
        }

        [Test]
        public void TheSignsFollowTheRulesTheLinesDo()
        {
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.Priority, MarkingApproach.Yield), Is.EqualTo(ApproachSign.GiveWay));
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.Priority, MarkingApproach.Stop), Is.EqualTo(ApproachSign.Stop));
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.Priority, MarkingApproach.Major), Is.EqualTo(ApproachSign.None));
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.AllWayStop, MarkingApproach.Major), Is.EqualTo(ApproachSign.Stop), "every road stops");
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.Roundabout, MarkingApproach.Yield), Is.EqualTo(ApproachSign.GiveWay), "an entry gives way to the ring");
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.Roundabout, MarkingApproach.Major), Is.EqualTo(ApproachSign.None), "the ring does not");
            Assert.That(JunctionMarkingRules.SignFor(MarkingControl.Signal, MarkingApproach.Yield), Is.EqualTo(ApproachSign.None), "signals have a stop line, no sign");
        }
    }
}
