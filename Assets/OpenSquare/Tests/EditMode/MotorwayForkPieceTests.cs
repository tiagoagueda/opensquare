using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A motorway's diverge or merge drawn as a piece of its own (#1250, #1200, #1204), without Unity: which nodes are
    /// pieces, the carriageway running through in line, the auxiliary lane growing from its edge, the gore opening to
    /// the nose, the slip road's push meeting the nose, left-hand traffic as the mirror image, and players' junctions
    /// left to their plates.
    /// </summary>
    public class MotorwayForkPieceTests
    {
        const float Lane = 3.5f;

        static Vector2 Dir(float degrees)
        {
            double r = degrees * Math.PI / 180.0;
            return new Vector2((float)Math.Sin(r), (float)Math.Cos(r)); // 0 degrees north, 90 east
        }

        static MotorwayForkPiece.Arm Road(float degrees, int lanes, bool arriving, bool link = false, float length = 400f, RoadClass roadClass = RoadClass.Motorway) =>
            new MotorwayForkPiece.Arm
            {
                Direction = Dir(degrees),
                DrivingLeft = -lanes * Lane * 0.5f,
                DrivingRight = lanes * Lane * 0.5f,
                Length = length,
                OneWay = true,
                Arriving = arriving,
                Link = link,
                MotorwayOrTrunk = roadClass == RoadClass.Motorway || roadClass == RoadClass.Trunk,
                DesignKmh = RoadCurves.DesignSpeedKmh(roadClass, link),
            };

        /// <summary>Four lanes come in from the south; three go on north and one leaves by a slip road <paramref name="linkDegrees"/> off north (east is right).</summary>
        static List<MotorwayForkPiece.Arm> Diverge3Plus1(float linkDegrees = 1.5f) => new List<MotorwayForkPiece.Arm>
        {
            Road(180f, 4, arriving: true),
            Road(0f, 3, arriving: false),
            Road(linkDegrees, 1, arriving: false, link: true),
        };

        [Test]
        public void ThreePlusOneDivergeRunsThroughWithTheStemsOuterLaneIntoTheSlipRoad()
        {
            MotorwayForkPiece.Plan p = MotorwayForkPiece.Layout(Diverge3Plus1());
            Assert.That(p.Valid, Is.True);
            Assert.That((p.Stem, p.Main, p.Link), Is.EqualTo((0, 1, 2)));
            Assert.That(p.Diverge, Is.True);
            Assert.That(p.Side, Is.EqualTo(1), "the slip road leaves to the right");
            // The three lanes run on in line with the stem's: the main moves half a lane away from the slip road at the node.
            Assert.That(p.MainShift, Is.EqualTo(-Lane * 0.5f).Within(1e-4f));
            Assert.That(MotorwayForkPiece.MainShiftAt(p, 0f), Is.EqualTo(-Lane * 0.5f).Within(1e-3f));
            Assert.That(MotorwayForkPiece.MainShiftAt(p, p.ShiftZero), Is.EqualTo(0f).Within(1e-4f));
            // The stem's fourth lane goes on as the auxiliary lane at full width: no taper, and its outer edge is the stem's.
            Assert.That(p.StartWidth, Is.EqualTo(Lane).Within(1e-4f));
            Assert.That(p.TaperEnd, Is.EqualTo(0f));
            float outer = p.Near + MotorwayForkPiece.MainShiftAt(p, 0f) + MotorwayForkPiece.Width(p, 0f);
            Assert.That(outer, Is.EqualTo(2f * Lane).Within(1e-3f));
            // Then the auxiliary lane, the gore from nothing to the nose's width, the nose.
            Assert.That(p.GoreStart, Is.GreaterThan(MotorwayForkPiece.MinLength));
            Assert.That(p.Nose, Is.GreaterThan(p.GoreStart));
            Assert.That(MotorwayForkPiece.Gap(p, p.GoreStart * 0.5f), Is.EqualTo(0f));
            Assert.That(MotorwayForkPiece.Gap(p, p.Nose), Is.EqualTo(MotorwayForkPiece.NoseWidth).Within(1e-4f));
            Assert.That(MotorwayForkPiece.Width(p, p.Nose), Is.EqualTo(Lane));
            Assert.That(p.Nose, Is.LessThanOrEqualTo(MotorwayForkPiece.MaxShare * 400f + 1e-3f));
        }

        [Test]
        public void TheSlipRoadsPushPutsItsInnerEdgeOnTheNose()
        {
            MotorwayForkPiece.Plan p = MotorwayForkPiece.Layout(Diverge3Plus1());
            float tan = p.Sin / p.Cos;
            float innerAtNose = p.Nose * tan + p.LinkPush - p.LinkInner / p.Cos;
            float mainEdge = p.Near + MotorwayForkPiece.MainShiftAt(p, p.Nose);
            Assert.That(innerAtNose - mainEdge, Is.EqualTo(MotorwayForkPiece.NoseWidth).Within(1e-3f));
            Assert.That(p.LinkTrim, Is.EqualTo(p.Nose / p.Cos).Within(1e-3f));

            // As the mesh builder applies it: exactly that push at the trim, nothing from PushZero on.
            RoadForks.Side side = MotorwayForkPiece.LinkFade(p, StripJoints.RightOf(Dir(0f)), p.LinkPush, 400f);
            Assert.That(side.InFork, Is.True);
            Assert.That(RoadForks.Shift(side, p.LinkTrim), Is.EqualTo(Math.Abs(p.LinkPush)).Within(1e-3f));
            Assert.That(RoadForks.Shift(side, p.PushZero), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(side.Push.X * p.LinkPush, Is.GreaterThan(0f), "pushed away from the main, to the east");
        }

        [Test]
        public void TwoPlusOneMergeGivesTheSlipRoadTheDownstreamLane()
        {
            // Traffic runs north: two lanes and a slip road from the right come in from the south, three lanes go on north.
            var arms = new List<MotorwayForkPiece.Arm>
            {
                Road(0f, 3, arriving: false),
                Road(180f, 2, arriving: true),
                Road(174f, 1, arriving: true, link: true),
            };
            MotorwayForkPiece.Plan p = MotorwayForkPiece.Layout(arms);
            Assert.That(p.Valid, Is.True);
            Assert.That((p.Stem, p.Main, p.Link), Is.EqualTo((0, 1, 2)));
            Assert.That(p.Diverge, Is.False);
            // Looking south along the main, east is on its left.
            Assert.That(p.Side, Is.EqualTo(-1));
            Assert.That(p.StartWidth, Is.EqualTo(Lane).Within(1e-4f), "the downstream third lane is the slip road's");
            Assert.That(p.MainShift, Is.EqualTo(-Lane * 0.5f).Within(1e-4f), "the two lanes go on in line with the downstream's other two");
            Assert.That(MotorwayForkPiece.Gap(p, p.Nose), Is.EqualTo(MotorwayForkPiece.NoseWidth).Within(1e-4f));
        }

        [Test]
        public void ThreeIntoThreeAndASlipRoadTapersTheLaneInFromTheNode()
        {
            var arms = new List<MotorwayForkPiece.Arm>
            {
                Road(180f, 3, arriving: true),
                Road(0f, 3, arriving: false),
                Road(6f, 1, arriving: false, link: true),
            };
            MotorwayForkPiece.Plan p = MotorwayForkPiece.Layout(arms);
            Assert.That(p.Valid, Is.True);
            Assert.That(p.MainShift, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(p.StartWidth, Is.EqualTo(0f));
            Assert.That(p.TaperEnd, Is.GreaterThan(0f));
            Assert.That(MotorwayForkPiece.Width(p, 0f), Is.EqualTo(0f));
            Assert.That(MotorwayForkPiece.Width(p, p.TaperEnd * 0.5f), Is.EqualTo(Lane * 0.5f).Within(1e-3f));
            Assert.That(MotorwayForkPiece.Width(p, p.TaperEnd), Is.EqualTo(Lane).Within(1e-4f));
            Assert.That(p.GoreStart, Is.GreaterThanOrEqualTo(p.TaperEnd));
        }

        [Test]
        public void LeftHandTrafficIsTheMirrorImage()
        {
            MotorwayForkPiece.Plan right = MotorwayForkPiece.Layout(Diverge3Plus1(1.5f));
            MotorwayForkPiece.Plan left = MotorwayForkPiece.Layout(Diverge3Plus1(-1.5f));
            Assert.That(left.Valid, Is.True);
            Assert.That(left.Side, Is.EqualTo(-1), "the slip road leaves to the left");
            Assert.That(left.MainShift, Is.EqualTo(right.MainShift).Within(1e-4f));
            Assert.That(left.StartWidth, Is.EqualTo(right.StartWidth).Within(1e-4f));
            Assert.That(left.GoreStart, Is.EqualTo(right.GoreStart).Within(1e-3f));
            Assert.That(left.Nose, Is.EqualTo(right.Nose).Within(1e-3f));
            Assert.That(left.LinkPush, Is.EqualTo(right.LinkPush).Within(1e-3f));

            // The pushes mirror too: the main moves east (away from a slip road on the west), the slip road west.
            Vector2 east = StripJoints.RightOf(Dir(0f));
            Assert.That(MotorwayForkPiece.MainFade(left, east, 400f).Push.X, Is.GreaterThan(0f));
            Assert.That(MotorwayForkPiece.MainFade(right, east, 400f).Push.X, Is.LessThan(0f));
            Assert.That(MotorwayForkPiece.LinkFade(left, east, left.LinkPush, 400f).Push.X * left.LinkPush, Is.LessThan(0f));
        }

        [Test]
        public void OnADeckItIsDrawnAsOnTheGroundButNotInATunnel()
        {
            // Decks are drawn at the main's own heights by the mesh builder; the layout is the same.
            MotorwayForkPiece.Plan ground = MotorwayForkPiece.Layout(Diverge3Plus1());
            Assert.That(ground.Valid, Is.True);
            List<MotorwayForkPiece.Arm> tunnel = Diverge3Plus1();
            MotorwayForkPiece.Arm a = tunnel[1];
            a.Tunnel = true;
            tunnel[1] = a;
            Assert.That(MotorwayForkPiece.Layout(tunnel).Valid, Is.False);
        }

        [Test]
        public void LengthsComeFromTheDesignSpeedAndStayWithinTheRoads()
        {
            MotorwayForkPiece.Plan motorway = MotorwayForkPiece.Layout(Diverge3Plus1(3f));
            var trunk = new List<MotorwayForkPiece.Arm>
            {
                Road(180f, 4, arriving: true, roadClass: RoadClass.Trunk),
                Road(0f, 3, arriving: false, roadClass: RoadClass.Trunk),
                Road(3f, 1, arriving: false, link: true, roadClass: RoadClass.Trunk),
            };
            MotorwayForkPiece.Plan slower = MotorwayForkPiece.Layout(trunk);
            Assert.That(motorway.Valid && slower.Valid, Is.True);
            Assert.That(motorway.GoreStart, Is.GreaterThan(slower.GoreStart), "a faster road has a longer auxiliary lane");

            // A short slip road: the piece shrinks to fit within its share of it.
            List<MotorwayForkPiece.Arm> shortLink = Diverge3Plus1(3f);
            MotorwayForkPiece.Arm l = shortLink[2];
            l.Length = 120f;
            shortLink[2] = l;
            MotorwayForkPiece.Plan fitted = MotorwayForkPiece.Layout(shortLink);
            Assert.That(fitted.Valid, Is.True);
            Assert.That(fitted.LinkTrim, Is.LessThanOrEqualTo(MotorwayForkPiece.MaxShare * 120f + 1e-3f));

            // Too short for a piece: drawn as before.
            l.Length = 15f;
            shortLink[2] = l;
            Assert.That(MotorwayForkPiece.Layout(shortLink).Valid, Is.False);
        }

        [Test]
        public void ASlipRoadLeavingSharplyEndsThePieceWhereItHasParted()
        {
            MotorwayForkPiece.Plan gentle = MotorwayForkPiece.Layout(Diverge3Plus1(3f));
            MotorwayForkPiece.Plan sharp = MotorwayForkPiece.Layout(Diverge3Plus1(30f));
            Assert.That(sharp.Valid, Is.True);
            Assert.That(sharp.Nose, Is.LessThan(gentle.Nose));
            Assert.That(Math.Abs(sharp.LinkPush), Is.LessThan(0.01f), "it reaches the nose on its own line");
        }

        [Test]
        public void PlayersJunctionsAndOtherNodesKeepTheirPlates()
        {
            // No slip road: a player's motorway junction, or a carriageway splitting in two.
            List<MotorwayForkPiece.Arm> arms = Diverge3Plus1();
            MotorwayForkPiece.Arm l = arms[2];
            l.Link = false;
            arms[2] = l;
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);

            // Two slip roads.
            arms = Diverge3Plus1();
            MotorwayForkPiece.Arm m = arms[1];
            m.Link = true;
            arms[1] = m;
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);

            // A two-way road, an avenue, four arms, traffic all one way in, a bend.
            arms = Diverge3Plus1();
            m = arms[1];
            m.OneWay = false;
            arms[1] = m;
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);
            arms = new List<MotorwayForkPiece.Arm>
            {
                Road(180f, 4, arriving: true, roadClass: RoadClass.Arterial),
                Road(0f, 3, arriving: false, roadClass: RoadClass.Arterial),
                Road(6f, 1, arriving: false, link: true, roadClass: RoadClass.Arterial),
            };
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);
            arms = Diverge3Plus1();
            arms.Add(Road(90f, 1, arriving: false));
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);
            arms = Diverge3Plus1();
            m = arms[1];
            m.Arriving = true;
            arms[1] = m;
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);
            arms = Diverge3Plus1();
            MotorwayForkPiece.Arm s = arms[0];
            s.Direction = Dir(135f);
            arms[0] = s;
            Assert.That(MotorwayForkPiece.Classify(arms, out _, out _, out _), Is.False);
        }

        [Test]
        public void TheJunctionPassKnowsTheForkPiece()
        {
            int motorway = (int)RoadClass.Motorway;
            var diverge = new[] { new JunctionArm(4, 0, motorway), new JunctionArm(0, 3, motorway), new JunctionArm(0, 1, motorway, link: true) };
            Assert.That(JunctionCoverage.IsMotorwayFork(diverge), Is.True);
            var merge = new[] { new JunctionArm(0, 3, motorway), new JunctionArm(2, 0, motorway), new JunctionArm(1, 0, motorway, link: true) };
            Assert.That(JunctionCoverage.IsMotorwayFork(merge), Is.True);

            // A carriageway splitting (no slip road), a player's junction, an avenue's slip road.
            Assert.That(JunctionCoverage.IsMotorwayFork(new[] { new JunctionArm(4, 0, motorway), new JunctionArm(0, 3, motorway), new JunctionArm(0, 1, motorway) }), Is.False);
            Assert.That(JunctionCoverage.IsMotorwayFork(new[] { new JunctionArm(1, 1, motorway), new JunctionArm(1, 1, motorway), new JunctionArm(0, 1, motorway, link: true) }), Is.False);
            int arterial = (int)RoadClass.Arterial;
            Assert.That(JunctionCoverage.IsMotorwayFork(new[] { new JunctionArm(4, 0, arterial), new JunctionArm(0, 3, arterial), new JunctionArm(0, 1, arterial, link: true) }), Is.False);
        }

        [Test]
        public void TheFadeIsStraightFromTheNodeToNothing()
        {
            RoadForks.Side side = MotorwayForkPiece.Fade(new Vector2(1f, 0f), 2f, 40f, 400f);
            Assert.That(RoadForks.Shift(side, 0f), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(RoadForks.Shift(side, 40f), Is.EqualTo(0f).Within(1e-4f));
            float last = float.MaxValue;
            for (float d = 0f; d <= 40f; d += 0.5f)
            {
                float shift = RoadForks.Shift(side, d);
                Assert.That(shift, Is.LessThanOrEqualTo(last + 1e-5f));
                last = shift;
            }

            Assert.That(MotorwayForkPiece.Fade(new Vector2(1f, 0f), 0f, 40f, 400f).InFork, Is.False);
        }
    }
}
