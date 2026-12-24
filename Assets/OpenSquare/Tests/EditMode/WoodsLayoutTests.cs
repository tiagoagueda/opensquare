using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Where the wild plants of the land cover stand, and the ground kept clear of them (issue #956), Unity-free.</summary>
    public class WoodsLayoutTests
    {
        static List<WildPlant> Square(float x, float z, LandCoverKind cover, float growth = -1f, bool broadleaf = false, uint seed = 7)
        {
            var list = new List<WildPlant>();
            WoodsLayout.Fill(x, z, cover, seed, growth, broadleaf, list);
            return list;
        }

        static int Count(LandCoverKind cover, WildRole role, float growth = -1f)
        {
            int n = 0;
            for (int j = 0; j < 40; j++)
            for (int i = 0; i < 40; i++)
            {
                foreach (WildPlant p in Square(i * WoodsLayout.Cell, j * WoodsLayout.Cell, cover, growth))
                {
                    if (p.Role == role) n++;
                }
            }

            return n;
        }

        [Test]
        public void WoodsAreThickHeathHasShrubsMarshesReedsAndRockBoulders()
        {
            const int squares = 1600;
            int conifers = Count(LandCoverKind.Woods, WildRole.Conifer), broadleaves = Count(LandCoverKind.Woods, WildRole.Broadleaf);
            Assert.That(conifers + broadleaves, Is.InRange(squares * 4, squares * 6), "four to six trees a square");
            Assert.That(broadleaves, Is.GreaterThan(0).And.LessThan(conifers / 3), "a conifer stand with a few broadleaves in it");
            Assert.That(Count(LandCoverKind.Heath, WildRole.Shrub), Is.EqualTo(squares * 3));
            Assert.That(Count(LandCoverKind.Heath, WildRole.Lone), Is.InRange(squares / 20, squares / 5), "a lone tree here and there");
            Assert.That(Count(LandCoverKind.Wetland, WildRole.Reed), Is.EqualTo(squares * 3));
            Assert.That(Count(LandCoverKind.Rock, WildRole.Rock), Is.InRange(squares / 5, squares / 2));
            Assert.That(Count(LandCoverKind.Open, WildRole.Lone), Is.InRange(1, squares / 20));
            Assert.That(Square(0f, 0f, LandCoverKind.Water), Is.Empty);
            Assert.That(Count(LandCoverKind.Sand, WildRole.Shrub), Is.InRange(1, squares / 10), "a bush here and there between the dunes (#961)");
            foreach (WildRole role in System.Enum.GetValues(typeof(WildRole))) Assert.That(Count(LandCoverKind.Salt, role), Is.Zero, "nothing on salt");
        }

        [Test]
        public void AFelledStandDrawsNoTreesAndAYoungOneSmallTrees()
        {
            Assert.That(Count(LandCoverKind.Woods, WildRole.Conifer, 0f) + Count(LandCoverKind.Woods, WildRole.Broadleaf, 0f), Is.EqualTo(0), "felled");
            Assert.That(Count(LandCoverKind.Woods, WildRole.Shrub, 0f), Is.EqualTo(1600), "regrowing as scrub");
            float young = 0f, old = 0f;
            foreach (WildPlant p in Square(160f, 320f, LandCoverKind.Woods, 0.1f)) young += p.Scale;
            foreach (WildPlant p in Square(160f, 320f, LandCoverKind.Woods, 1f)) old += p.Scale;
            Assert.That(young, Is.LessThan(old * 0.7f));
        }

        [Test]
        public void TheSameSquareGetsTheSamePlantsInsideIt()
        {
            List<WildPlant> a = Square(480f, -96f, LandCoverKind.Woods, -1f, true), b = Square(480f, -96f, LandCoverKind.Woods, -1f, true);
            Assert.That(b.Count, Is.EqualTo(a.Count));
            bool far = false;
            for (int k = 0; k < a.Count; k++)
            {
                Assert.That(b[k].X, Is.EqualTo(a[k].X));
                Assert.That(b[k].Z, Is.EqualTo(a[k].Z));
                Assert.That(b[k].Pick, Is.EqualTo(a[k].Pick));
                Assert.That(a[k].X, Is.InRange(480f, 496f));
                Assert.That(a[k].Z, Is.InRange(-96f, -80f));
                far |= a[k].Far;
            }

            int farTrees = 0, trees = 0;
            for (int i = 0; i < 400; i++)
            {
                foreach (WildPlant p in Square(i * 16f, 0f, LandCoverKind.Woods))
                {
                    trees++;
                    if (p.Far) farTrees++;
                }
            }

            Assert.That(farTrees, Is.InRange(trees / 5, trees / 2), "about one tree in three is drawn far off");
            Assert.That(Square(480f, -96f, LandCoverKind.Woods, -1f, true, 8)[0].X, Is.Not.EqualTo(a[0].X), "another seed, other places");
        }

        [Test]
        public void ClearedGroundCoversRoadsAndPlotsTurnedAnyWay()
        {
            var clear = new GroundClearing();
            clear.AddSegment(0f, 0f, 200f, 200f, 6f);
            clear.AddRect(500f, 500f, 20f, 10f, 0f, 1f);
            clear.AddDisc(-300f, 40f, 15f);
            Assert.That(clear.Count, Is.EqualTo(3));
            Assert.That(clear.Covers(100f, 100f), Is.True, "on the road");
            Assert.That(clear.Covers(104f, 96f), Is.True, "within its half width");
            Assert.That(clear.Covers(110f, 90f), Is.False, "beside it");
            Assert.That(clear.Covers(-3f, -3f), Is.True, "its squared-off end");
            Assert.That(clear.Covers(-8f, -8f), Is.False);
            Assert.That(clear.Covers(505f, 518f), Is.True, "the plot runs north");
            Assert.That(clear.Covers(518f, 505f), Is.False);
            Assert.That(clear.Covers(-300f, 54f), Is.True);
            Assert.That(clear.Covers(-300f, 60f), Is.False);
            clear.Clear();
            Assert.That(clear.Covers(100f, 100f), Is.False);
        }
    }
}
