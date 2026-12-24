using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// How the platform offers look (#1538): a mined cavern checked and drawn with one arched roof, and the fill under a
    /// platform over an embankment's slope. Unity-free.
    /// </summary>
    public class PlatformOfferLooksTests
    {
        static readonly UndergroundOwner s_Station = new UndergroundOwner(UndergroundKind.Station, 1), s_Tunnel = new UndergroundOwner(UndergroundKind.Tunnel, 2);

        // 60 m along z, 20 m wide, from 0 to 9 m up; springing at 6 m when arched.
        static UndergroundVolume Hall(float crown) => UndergroundVolume.Box(s_Station, 0f, 0f, Vector2.UnitY, 60f, 20f, 9f, 0f, crown);

        /// <summary>A tube 1 m high along the hall, <paramref name="x"/> m from its middle, its underside at <paramref name="bottom"/>.</summary>
        static UndergroundVolume Beside(float x, float bottom) => UndergroundVolume.Box(s_Tunnel, x, 0f, Vector2.UnitY, 60f, 1f, bottom + 1f, bottom);

        [Test]
        public void AnArchedRoofIsLowerTowardsTheWalls()
        {
            UndergroundVolume v = Hall(3f);
            Assert.That(v.Top, Is.EqualTo(9f).Within(1e-4f), "the crown is where the box's roof is");
            Assert.That(v.RoofAt(0f), Is.EqualTo(4.5f).Within(1e-4f));
            Assert.That(v.RoofAt(10f), Is.EqualTo(1.5f).Within(1e-4f), "the springing");
            Assert.That(v.RoofAt(-6f), Is.EqualTo(4.5f - 3f * 0.2f).Within(1e-3f), "half an ellipse");
            Assert.That(v.Raised(5f).CrownRise, Is.EqualTo(3f), "moved with its roof");
            Assert.That(Hall(0f).RoofAt(10f), Is.EqualTo(4.5f).Within(1e-4f), "a box stays flat");
        }

        [Test]
        public void WorksPassOverTheHaunchOfACavernButNotOfABox()
        {
            // Over the wall, at 8.2 m: the arch there is at most 7.3 m, a box's roof at 9.
            UndergroundVolume tube = Beside(9.2f, 8.2f);
            Assert.That(ClashCheck.Find(tube, new[] { Hall(0f) }).Count, Is.EqualTo(1));
            Assert.That(ClashCheck.Find(tube, new[] { Hall(3f) }), Is.Empty);
            Assert.That(ClashCheck.Find(Hall(3f), new[] { tube }), Is.Empty, "whichever is new");
            Assert.That(ClashCheck.Find(Beside(0f, 8.2f), new[] { Hall(3f) }).Count, Is.EqualTo(1), "the crown is in the way");
            Assert.That(ClashCheck.Find(Beside(9.2f, 5f), new[] { Hall(3f) }).Count, Is.EqualTo(1), "and the wall");
        }

        [Test]
        public void NoCornerOfTheArchIsMissedByTheCheck()
        {
            UndergroundVolume v = Hall(3f);
            for (float x = -9.4f; x <= 9.4f; x += 0.2f)
            {
                float roof = 4.5f + Math.Max(v.RoofAt(x - 0.5f), v.RoofAt(x + 0.5f));
                Assert.That(ClashCheck.Find(Beside(x, roof - 0.05f), new[] { v }).Count, Is.EqualTo(1), "just inside at " + x);
            }
        }

        [Test]
        public void AClashWithACavernSaysHowFarToMoveAndCountsItsLengthOnce()
        {
            UndergroundVolume tube = Beside(0f, 5.5f);
            Clash box = ClashCheck.Find(tube, new[] { Hall(0f) })[0], cavern = ClashCheck.Find(tube, new[] { Hall(3f) })[0];
            Assert.That(cavern.Length, Is.EqualTo(box.Length).Within(1e-3f));
            Assert.That(cavern.Length, Is.EqualTo(60f).Within(1e-3f));
            Assert.That(cavern.RaiseBy, Is.EqualTo(3.5f).Within(1e-3f), "over the crown, though it met only the lower part");
            Assert.That(cavern.LowerBy, Is.EqualTo(box.LowerBy).Within(1e-3f));
            UndergroundVolume moved = tube.Raised(cavern.RaiseBy + 0.01f);
            Assert.That(ClashCheck.Find(moved, new[] { Hall(3f) }), Is.Empty);
        }

        [Test]
        public void ACavernHasTheBoxsSizeAndAnArch()
        {
            var size = new StationBox(100f, 14f, 9f);
            UndergroundVolume box = size.Volume(1, 0f, 0f, Vector2.UnitY, -40f), cavern = size.Volume(1, 0f, 0f, Vector2.UnitY, -40f, cavern: true);
            Assert.That(box.CrownRise, Is.Zero);
            Assert.That(cavern.CrownRise, Is.EqualTo(14f * TunnelJunctions.CrownRiseShare).Within(1e-3f));
            Assert.That(cavern.Top, Is.EqualTo(box.Top));
            Assert.That(cavern.Bottom, Is.EqualTo(box.Bottom));
            Assert.That(new StationBox(100f, 60f, 9f).CrownRise, Is.EqualTo(3f), "a wide low one keeps its headroom at the walls");
        }

        [Test]
        public void TheCavernIsDrawnWithTheRoofItIsCheckedWith()
        {
            UndergroundVolume v = Hall(3f);
            var faces = new List<CavernShell.Quad>();
            CavernShell.Faces(v, faces);
            float crown = float.MinValue, floor = float.MaxValue, roofArea = 0f;
            foreach (CavernShell.Quad q in faces)
            {
                foreach (System.Numerics.Vector3 p in new[] { q.A, q.B, q.C, q.D })
                {
                    Assert.That(Math.Abs(p.X), Is.LessThanOrEqualTo(30f + 1e-3f));
                    Assert.That(Math.Abs(p.Y), Is.LessThanOrEqualTo(10f + 1e-3f));
                    Assert.That(p.Z, Is.LessThanOrEqualTo(v.RoofAt(p.Y) + 1e-3f), "never over the arch");
                    crown = Math.Max(crown, p.Z);
                    floor = Math.Min(floor, p.Z);
                }

                System.Numerics.Vector3 n = System.Numerics.Vector3.Cross(q.B - q.A, q.C - q.A);
                Assert.That(Math.Abs(System.Numerics.Vector3.Dot(n, q.D - q.A)), Is.LessThan(1e-2f), "flat");
                if (Math.Min(Math.Min(q.A.Z, q.B.Z), Math.Min(q.C.Z, q.D.Z)) >= 1.4f) roofArea += Math.Abs((q.C.X - q.B.X) * (q.B.Y - q.A.Y));
            }

            Assert.That(crown, Is.EqualTo(4.5f).Within(1e-3f));
            Assert.That(floor, Is.EqualTo(-4.5f).Within(1e-3f));
            Assert.That(roofArea, Is.InRange(0.15f * 1200f, 0.4f * 1200f), "ribs, open between them");
        }

        // ---- the fill under a platform -------------------------------------------------------------------------------

        [Test]
        public void ThePlatformOverASlopeIsFilledDownToTheGround([Values(1f, -1f)] float side)
        {
            // Track along z at height 10; the platform from 1.5 to 5.5 m beside it, its deck at 10.55; the ground falls away from 3 m out.
            var edge = new List<float3>();
            var back = new List<float3>();
            for (int i = 0; i <= 10; i++)
            {
                edge.Add(new float3(side * 1.5f, 10.55f, i * 5f));
                back.Add(new float3(side * 5.5f, 10.55f, i * 5f));
            }

            float Ground(float3 p) => 10f - Math.Max(0f, Math.Abs(p.x) - 3f) / 1.5f;
            var sweep = new PlatformSweep();
            sweep.AddFooting(edge, back, 0.85f, Ground);
            List<int> t = sweep.Triangles[PlatformSweep.Concrete];
            Assert.That(t.Count, Is.GreaterThan(0));
            float lowest = float.MaxValue;
            for (int i = 0; i < t.Count; i += 3)
            {
                float3 a = sweep.Vertices[t[i]], b = sweep.Vertices[t[i + 1]], c = sweep.Vertices[t[i + 2]];
                if (math.lengthsq(math.cross(b - a, c - a)) < 1e-8f) continue; // where a wall runs out into the ground, half its quad has no size
                Assert.That(sweep.Faces(t[i], t[i + 1], t[i + 2], sweep.Normals[t[i]]), Is.True, "seen from outside");
                float3 middle = (sweep.Vertices[t[i]] + sweep.Vertices[t[i + 1]] + sweep.Vertices[t[i + 2]]) / 3f - new float3(side * 3.5f, 0f, 25f);
                Assert.That(math.dot(middle * new float3(1f, 0f, 1f), sweep.Normals[t[i]]), Is.GreaterThan(0f), "and facing out of the platform");
            }

            foreach (float3 v in sweep.Vertices)
            {
                Assert.That(v.y, Is.LessThanOrEqualTo(9.7f + 1e-3f), "from where the sides end");
                lowest = Math.Min(lowest, v.y);
            }

            Assert.That(lowest, Is.EqualTo(10f - 2.5f / 1.5f - PlatformSweep.FootingInGround).Within(1e-3f), "into the ground at the back");

            var level = new PlatformSweep();
            level.AddFooting(edge, back, 0.85f, _ => 10f);
            Assert.That(level.Vertices, Is.Empty, "nothing on level ground");
        }
    }
}
