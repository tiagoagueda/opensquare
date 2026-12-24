using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Networks.Parallel;

namespace OpenSquare.Tests
{
    /// <summary>Copies along a curve or a kerb at regular spacing (issue #704).</summary>
    public class AlongPathTests
    {
        static PlanarPoint P(double x, double z) => new PlanarPoint(x, z);

        [Test]
        public void ARowKeepsItsSpacingAcrossPiecesAndHeadsAlongThePath()
        {
            var path = new[] { PlanarCubic.Line(P(0, 0), P(15, 0)), PlanarCubic.Line(P(15, 0), P(15, 15)) };
            var row = AlongPath.Row(path, 10, 0, 100);
            Assert.That(row.Count, Is.EqualTo(4));
            Assert.That(row[2].point.X, Is.EqualTo(15).Within(1e-6));
            Assert.That(row[2].point.Z, Is.EqualTo(5).Within(1e-6));
            Assert.That(row[0].heading, Is.EqualTo(90).Within(1e-6));
            Assert.That(row[3].heading, Is.EqualTo(0).Within(1e-6));
            Assert.That(AlongPath.Row(path, 10, 180, 2).Count, Is.EqualTo(2));
            Assert.That(AlongPath.Row(path, 10, 180, 2)[0].heading, Is.EqualTo(270).Within(1e-6));
        }

        [Test]
        public void ARowOnAnArcIsSpacedAlongTheCurve()
        {
            var path = new[] { PlanarCubic.Arc(P(0, 0), P(0, 1), 50, System.Math.PI / 2) };
            var row = AlongPath.Row(path, 13, 0, 100);
            for (int i = 1; i < row.Count; i++)
            {
                double chord = PlanarPoint.Distance(row[i - 1].point, row[i].point);
                Assert.That(chord, Is.EqualTo(100 * System.Math.Sin(13.0 / 100)).Within(0.02));
            }
        }

        [Test]
        public void RunPiecesCoverThePathWithoutAGap()
        {
            var path = new[] { PlanarCubic.Line(P(0, 0), P(25, 0)) };
            var run = AlongPath.Run(path, 4, 0, 100);
            Assert.That(run.Count, Is.EqualTo(7));
            Assert.That(run[0].point.X, Is.EqualTo(2).Within(1e-6));
            Assert.That(run[6].point.X, Is.EqualTo(23).Within(1e-6));
            Assert.That(run[0].heading, Is.EqualTo(0).Within(1e-6));
            for (int i = 1; i < run.Count; i++) Assert.That(run[i].point.X - run[i - 1].point.X, Is.LessThanOrEqualTo(4 + 1e-6));
        }
    }
}
