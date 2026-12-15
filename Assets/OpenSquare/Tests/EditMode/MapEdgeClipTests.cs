using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A landmark longer than the map is drawn only as far as the map goes (issue #1110, <see cref="MapEdgeClip"/>):
    /// its triangles cut along the edge, nothing left beyond it.
    /// </summary>
    public class MapEdgeClipTests
    {
        // Rows: x, z across the map, then one carried value (a texture coordinate).
        static float[] V(float x, float z, float u) => new[] { x, z, u };

        static double Area(List<float[]> v, List<int> t)
        {
            double area = 0;
            for (int i = 0; i < t.Count; i += 3)
            {
                float[] a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                area += ((b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])) * 0.5;
            }

            return area;
        }

        [Test]
        public void BoundsTellWhetherAModelIsInsideOutsideOrAcrossTheEdge()
        {
            Assert.That(MapEdgeClip.FitOf(-10, -10, 10, 10, -250, -250, 250, 250), Is.EqualTo(MapEdgeClip.Fit.Inside));
            Assert.That(MapEdgeClip.FitOf(300, -10, 320, 10, -250, -250, 250, 250), Is.EqualTo(MapEdgeClip.Fit.Outside));
            Assert.That(MapEdgeClip.FitOf(-150, -446, 150, 442, -250, -250, 250, 250), Is.EqualTo(MapEdgeClip.Fit.Across));
        }

        [Test]
        public void ATriangleInsideIsKeptAndOneOutsideLeftOut()
        {
            var v = new List<float[]> { V(0, 0, 0), V(10, 0, 1), V(0, 10, 2), V(300, 0, 0), V(310, 0, 0), V(300, 10, 0) };
            var outV = new List<float[]>();
            var outT = new List<int>();
            MapEdgeClip.Clip(v, new[] { 0, 1, 2, 3, 4, 5 }, -250, -250, 250, 250, outV, outT);
            Assert.That(outT, Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(outV.Count, Is.EqualTo(3));
        }

        [Test]
        public void ATriangleAcrossTheEdgeIsCutAlongItKeepingItsWindingAndValues()
        {
            // A deck strip from x = 200 to x = 300 across the map's east edge at 250.
            var v = new List<float[]> { V(200, 0, 0), V(300, 0, 1), V(300, 20, 1), V(200, 20, 0) };
            var outV = new List<float[]>();
            var outT = new List<int>();
            MapEdgeClip.Clip(v, new[] { 0, 2, 1, 0, 3, 2 }, -250, -250, 250, 250, outV, outT);
            foreach (float[] p in outV) Assert.That(p[0], Is.LessThanOrEqualTo(250f), "nothing beyond the edge");
            Assert.That(System.Math.Abs(Area(outV, outT)), Is.EqualTo(50 * 20).Within(1e-3), "the half inside, whole");
            Assert.That(System.Math.Sign(Area(outV, outT)), Is.EqualTo(System.Math.Sign(Area(v, new List<int> { 0, 2, 1, 0, 3, 2 }))), "the same winding");
            foreach (float[] p in outV)
            {
                if (p[0] == 250f) Assert.That(p[2], Is.EqualTo(0.5f).Within(1e-6), "values taken in proportion at the cut");
            }
        }

        [Test]
        public void ATriangleOverACornerIsCutOnBothSides()
        {
            var v = new List<float[]> { V(240, 240, 0), V(260, 240, 0), V(240, 260, 0) };
            var outV = new List<float[]>();
            var outT = new List<int>();
            MapEdgeClip.Clip(v, new[] { 0, 1, 2 }, -250, -250, 250, 250, outV, outT);
            foreach (float[] p in outV) Assert.That(p[0] <= 250f && p[1] <= 250f, Is.True);
            Assert.That(System.Math.Abs(Area(outV, outT)), Is.EqualTo(100).Within(1e-3));
        }
    }
}
