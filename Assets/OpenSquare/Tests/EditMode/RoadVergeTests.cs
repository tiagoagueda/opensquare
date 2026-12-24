using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Networks.Parallel;

namespace OpenSquare.Tests
{
    /// <summary>Following a road with a line or a row (issues #696, #704).</summary>
    public class RoadVergeTests
    {
        static PlanarPoint P(double x, double z) => new PlanarPoint(x, z);

        static RoadStretch Straight(ulong id, double x0, double z0, double x1, double z1, bool pavement = false) =>
            new RoadStretch(id, PlanarCubic.Line(P(x0, z0), P(x1, z1)), 6.0, pavement, pavement);

        static double Verge(RoadStretch s, bool right) => RoadVerge.Offset(s.HalfWidth, s.Pavement(right), false);

        [Test]
        public void PolesStandAtTheBackOfAPavementAndOutsideAnyOtherEdge()
        {
            Assert.That(RoadVerge.Offset(6, true, false), Is.EqualTo(5.4).Within(1e-9));
            Assert.That(RoadVerge.Offset(6, false, false), Is.EqualTo(7.5).Within(1e-9));
            Assert.That(RoadVerge.Offset(6, true, true), Is.EqualTo(7.0).Within(1e-9));
        }

        [Test]
        public void AClickFarFromTheRoadDoesNotFollowIt()
        {
            var chain = new RoadChain();
            Assert.That(chain.Start(Straight(1, 0, 0, 100, 0), P(10, 13)), Is.False);
            Assert.That(chain.Active, Is.False);
            Assert.That(chain.Start(Straight(1, 0, 0, 100, 0), P(10, 11)), Is.True);
        }

        [Test]
        public void TheLineKeepsToTheSideTheCursorIsOnEitherWayAlongTheRoad()
        {
            var chain = new RoadChain();
            RoadStretch road = Straight(1, 0, 0, 100, 0);
            chain.Start(road, P(10, 7));                       // north of a road heading east: its left
            chain.Move(P(80, 7), road);
            List<PlanarCubic> path = chain.Beside(Verge);
            Assert.That(path[0].A.X, Is.EqualTo(10).Within(1e-6));
            Assert.That(path[path.Count - 1].D.X, Is.EqualTo(80).Within(1e-6));
            Assert.That(path[0].A.Z, Is.EqualTo(7.5).Within(1e-6));

            chain.Move(P(2, -7), road);                        // back past the start, on the south side
            path = chain.Beside(Verge);
            Assert.That(path[0].A.X, Is.EqualTo(10).Within(1e-6));
            Assert.That(path[path.Count - 1].D.X, Is.EqualTo(2).Within(1e-6));
            Assert.That(path[0].A.Z, Is.EqualTo(-7.5).Within(1e-6));
        }

        [Test]
        public void ItCarriesOnThroughAJunctionAndComesBackFromASideStreet()
        {
            var chain = new RoadChain();
            RoadStretch first = Straight(1, 0, 0, 100, 0), side = Straight(2, 100, 0, 100, -80), on = Straight(3, 200, 0, 100, 0);
            chain.Start(first, P(10, -7));
            chain.Move(P(90, -7), first);
            chain.Move(P(107, -30), side);
            Assert.That(chain.Count, Is.EqualTo(2));
            chain.Move(P(160, -7), on);                        // the continuation, drawn the other way round
            Assert.That(chain.Count, Is.EqualTo(2));
            Assert.That(chain.OffRoad, Is.False);
            List<PlanarCubic> path = chain.Beside(Verge);
            Assert.That(path[path.Count - 1].D.X, Is.EqualTo(160).Within(1e-6));
            Assert.That(path[path.Count - 1].D.Z, Is.EqualTo(-7.5).Within(1e-6));
        }

        [Test]
        public void TheFirstStretchTurnsRoundWhenTheDragGoesTheOtherWay()
        {
            var chain = new RoadChain();
            RoadStretch first = Straight(1, 0, 0, 100, 0), before = Straight(2, -100, 0, 0, 0);
            chain.Start(first, P(40, 7));
            chain.Move(P(-50, 7), before);
            Assert.That(chain.Count, Is.EqualTo(2));
            List<PlanarCubic> path = chain.Beside(Verge);
            Assert.That(path[0].A.X, Is.EqualTo(40).Within(1e-6));
            Assert.That(path[path.Count - 1].D.X, Is.EqualTo(-50).Within(1e-6));
            Assert.That(path[path.Count - 1].D.Z, Is.EqualTo(7.5).Within(1e-6));
        }

        [Test]
        public void ARoadThatDoesNotJoinIsNotTaken()
        {
            var chain = new RoadChain();
            RoadStretch road = Straight(1, 0, 0, 100, 0), other = Straight(2, 0, 40, 100, 40);
            chain.Start(road, P(10, 7));
            chain.Move(P(50, 40), other);
            Assert.That(chain.Count, Is.EqualTo(1));
            Assert.That(chain.OffRoad, Is.True);
        }

        [Test]
        public void WhereTheDragLeavesTheRoadTheLineLeavesIt()
        {
            var chain = new RoadChain();
            RoadStretch road = Straight(1, 0, 0, 100, 0);
            chain.Start(road, P(10, 7));
            chain.Move(P(60, 7), road);
            chain.Move(P(80, 50), null);
            List<PlanarCubic> path = chain.Beside(Verge);
            Assert.That(path[path.Count - 1].A.X, Is.EqualTo(60).Within(1e-6));
            Assert.That(path[path.Count - 1].D.X, Is.EqualTo(80).Within(1e-6));
            Assert.That(path[path.Count - 1].D.Z, Is.EqualTo(50).Within(1e-6));
            Assert.That(chain.Beside(Verge, tail: false)[0].D.X, Is.EqualTo(60).Within(1e-6));
        }

        [Test]
        public void ItFollowsABend()
        {
            var bend = new RoadStretch(1, PlanarCubic.Arc(P(0, 0), P(0, 1), 60, System.Math.PI / 2), 6, false, false);
            var chain = new RoadChain();
            chain.Start(bend, P(-7, 0));                        // left of a right-hand bend: the outside
            chain.Move(bend.Curve.Position(1) + P(0, 7), bend);
            List<PlanarCubic> path = chain.Beside(Verge);
            foreach (PlanarPoint j in RoadVerge.Spans(path))
            {
                Assert.That(PlanarPoint.Distance(j, P(60, 0)), Is.EqualTo(67.5).Within(0.05));
            }
        }

        [Test]
        public void TheCornerOfAJunctionNeitherLoopsNorGaps()
        {
            var chain = new RoadChain();
            RoadStretch first = Straight(1, 0, 0, 100, 0), up = Straight(2, 100, 0, 100, 100);
            chain.Start(first, P(10, 7));
            chain.Move(P(93, 60), up);                          // the inside of a left turn
            List<PlanarCubic> path = chain.Beside(Verge);
            for (int i = 1; i < path.Count; i++) Assert.That(PlanarPoint.Distance(path[i - 1].D, path[i].A), Is.LessThan(0.01));
            Assert.That(PlanarPath.Length(path), Is.EqualTo(82.5 + 52.5).Within(0.2));
        }

        [Test]
        public void SpansOnABendStayNearItAndKeepTheirLength()
        {
            var bend = new List<PlanarCubic> { PlanarCubic.Arc(P(0, 0), P(0, 1), 60, System.Math.PI / 2), PlanarCubic.Line(P(60, 60), P(200, 60)) };
            List<PlanarPoint> joints = RoadVerge.Spans(bend);
            Assert.That(PlanarPoint.Distance(joints[0], P(0, 0)), Is.LessThan(1e-9));
            Assert.That(PlanarPoint.Distance(joints[joints.Count - 1], P(200, 60)), Is.LessThan(1e-9));
            for (int i = 1; i < joints.Count; i++)
            {
                double span = PlanarPoint.Distance(joints[i - 1], joints[i]);
                Assert.That(span, Is.LessThanOrEqualTo(RoadVerge.MaxSpan + 1e-6));
                Assert.That(span, Is.GreaterThan(RoadVerge.MinSpan - 0.5));
                double off = PlanarPath.DistanceTo(bend, PlanarPoint.Lerp(joints[i - 1], joints[i], 0.5));
                Assert.That(off, Is.LessThan(ParallelLayout.SpanSagitta + 0.03), "span " + i);
            }
        }

        [Test]
        public void SpansAreNeitherTooLongNorTooShort()
        {
            var path = new List<PlanarCubic>
            {
                PlanarCubic.Line(P(0, 0), P(120, 0)),
                PlanarCubic.Line(P(120, 0), P(121, 0)),
                PlanarCubic.Line(P(121, 0), P(121, 30)),
            };
            List<PlanarPoint> joints = RoadVerge.Spans(path);
            for (int i = 1; i < joints.Count; i++)
            {
                double span = PlanarPoint.Distance(joints[i - 1], joints[i]);
                Assert.That(span, Is.LessThanOrEqualTo(RoadVerge.MaxSpan + 1e-6));
                Assert.That(span, Is.GreaterThanOrEqualTo(RoadVerge.MinSpan - 0.5));
            }

            Assert.That(joints[0].X, Is.EqualTo(0).Within(1e-9));
            Assert.That(joints[joints.Count - 1].Z, Is.EqualTo(30).Within(1e-6));
            Assert.That(RoadVerge.Lines(joints).Count, Is.EqualTo(joints.Count - 1));
        }
    }
}
