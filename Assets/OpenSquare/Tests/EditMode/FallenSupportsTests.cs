using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>The supports of a line a storm brought down, lying on the ground (issues #580 and #890, <see cref="FallenSupports"/>).</summary>
    public class FallenSupportsTests
    {
        static List<FallenSupport> Lay(float length, ushort rating, bool atA = true, bool atB = true, Func<Vector2, float> ground = null, int seed = 3)
        {
            var into = new List<FallenSupport>();
            FallenSupports.Lay(new Vector3(0, 0, 0), new Vector3(length, 0, 0), rating, seed, atA, atB, ground ?? (_ => 0f), into);
            return into;
        }

        [Test]
        public void ThePolesLieWhereTheyStoodAtTheLinesSpacing()
        {
            float spacing = OverheadSpans.SupportSpacing(4);
            List<FallenSupport> poles = Lay(spacing * 5, 4);
            Assert.That(poles.Count, Is.EqualTo(6));
            for (int k = 0; k < poles.Count; k++)
            {
                Assert.That(poles[k].X, Is.EqualTo(spacing * k).Within(1e-3));
                Assert.That(poles[k].Z, Is.EqualTo(0f).Within(1e-4));
            }

            // Another line stands its pole at an end: that one is not laid down here.
            Assert.That(Lay(spacing * 5, 4, atA: false).Count, Is.EqualTo(5));
            Assert.That(Lay(spacing * 5, 4, atA: false, atB: false).Count, Is.EqualTo(4));
            Assert.That(Lay(0.5f, 4), Is.Empty, "no line to speak of");
        }

        [Test]
        public void TheyFallAcrossTheLineAtASlant()
        {
            // The line runs east (yaw 90°): a pole falls north or south, within 40° of square.
            foreach (FallenSupport f in Lay(400f, 4))
            {
                double across = Math.Abs(Math.Cos(f.Yaw - Math.PI / 2));
                Assert.That(across, Is.LessThan(Math.Cos(Math.PI / 2 - 0.71)), "more across the line than along it");
            }

            List<FallenSupport> all = Lay(400f, 4);
            Assert.That(all.Select(f => Math.Sign(Math.Cos(f.Yaw))).Distinct().Count(), Is.EqualTo(2), "some each way");
        }

        [Test]
        public void TheyLieFlatOnLevelGroundAndAlongASlope()
        {
            foreach (FallenSupport f in Lay(200f, 4))
            {
                Assert.That(f.Pitch, Is.EqualTo((float)Math.PI / 2).Within(1e-5), "a quarter turn from standing");
                Assert.That(f.Y, Is.EqualTo(OverheadSpans.SupportWidth(4) * 0.5f).Within(1e-5), "on its side, its middle a radius up");
            }

            // Ground rising to the north: a pole fallen north is tipped less than a quarter turn, one fallen south more.
            foreach (FallenSupport f in Lay(400f, 4, ground: p => p.Y * 0.2f))
            {
                bool north = Math.Cos(f.Yaw) > 0;
                if (north) Assert.That(f.Pitch, Is.LessThan(Math.PI / 2));
                else Assert.That(f.Pitch, Is.GreaterThan(Math.PI / 2));
                // Its top on the ground: where it fell to, the tipped length meets the ground there.
                float tall = OverheadSpans.SupportHeight(4);
                double reach = tall * Math.Sin(f.Pitch), rise = tall * Math.Cos(f.Pitch);
                double topZ = f.Z + Math.Cos(f.Yaw) * reach;
                Assert.That(rise, Is.EqualTo(topZ * 0.2 - 0).Within(tall * 0.05), "lies along the ground");
            }
        }

        [Test]
        public void PylonsLieOnTheirSideWithTheirArmsFlat()
        {
            float spacing = OverheadSpans.SupportSpacing(1500);
            List<FallenSupport> pylons = Lay(spacing * 3, 1500);
            Assert.That(pylons.Count, Is.EqualTo(4));
            Assert.That(pylons.All(p => p.Roll == 0f), "not turned about their length");
            Assert.That(pylons.All(p => p.Y > 1f), "lifted by the lattice's depth");
            Assert.That(Lay(200f, 4, seed: 5).Any(p => p.Roll != 0f), "a pole comes to rest any way round");
        }
    }
}
