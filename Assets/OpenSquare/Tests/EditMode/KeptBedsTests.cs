using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The roads whose ground another road's grading leaves alone (<see cref="KeptBeds"/>, #1205, #1207): whichever of two
    /// roads near each other is graded last, each keeps its own bed, the one that leads to a bridge first.
    /// </summary>
    public class KeptBedsTests
    {
        /// <summary>A road along z, 100 m long, 7 m to each side of x.</summary>
        static KeptBeds.Strip Road(float x, float y, bool deck = false, bool link = false, bool bridgeAtEnd = false, float from = 0f,
            float halfWidth = 7f, bool followsGround = false) => new KeptBeds.Strip
        {
            X = new[] { x, x, x },
            Y = new[] { y, y, y },
            Z = new[] { from, from + 50f, from + 100f },
            HalfWidth = halfWidth,
            Deck = deck,
            Link = link,
            StructureAtEnd = bridgeAtEnd,
            FollowsGround = followsGround,
        };

        static KeptBeds Beside(KeptBeds.Strip own, params KeptBeds.Strip[] others)
        {
            var keep = new KeptBeds(own);
            foreach (KeptBeds.Strip s in others) keep.Add(s);
            return keep;
        }

        [Test]
        public void ACuttingStopsAtTheBedBesideIt()
        {
            KeptBeds keep = Beside(Road(0f, 5f), Road(20f, 12f));
            Assert.That(keep.Height(20f, 50f, 12f, 8f, 20f), Is.EqualTo(12f), "the other road's bed stays");
            Assert.That(keep.Height(27.5f, 50f, 12f, 10f, 27.5f), Is.EqualTo(12f), "and a metre beyond its kerb");
            Assert.That(keep.Height(10f, 50f, 12f, 7f, 10f), Is.EqualTo(7f), "the ground between them is the cutting's");
            Assert.That(keep.Height(3f, 50f, 12f, 5f, 3f), Is.EqualTo(5f), "its own bed is its own");
        }

        [Test]
        public void WhereTwoBedsOverlapEachPointIsOneRoadsWhicheverIsGradedLast()
        {
            KeptBeds.Strip low = Road(0f, 5f), high = Road(10f, 8f);
            KeptBeds gradingLow = Beside(low, high), gradingHigh = Beside(high, low);
            for (float x = -6f; x <= 16f; x += 1.5f)
            {
                bool lowHasIt = gradingLow.Height(x, 50f, 8f, 5f, System.Math.Abs(x)) == 5f;
                bool highHasIt = gradingHigh.Height(x, 50f, 5f, 8f, System.Math.Abs(x - 10f)) == 8f;
                Assert.That(lowHasIt, Is.Not.EqualTo(highHasIt), $"at {x} m across");
            }
        }

        [Test]
        public void TheRoadThatLeadsToABridgeHasTheOverlapNearIt()
        {
            KeptBeds.Strip plain = Road(0f, 5f), toBridge = Road(10f, 12f, link: true, bridgeAtEnd: true);
            KeptBeds keep = Beside(plain, toBridge);
            Assert.That(keep.Height(4f, 95f, 12f, 5f, 4f), Is.EqualTo(12f), "near the bridge its approach has it, a slip road's too");
            Assert.That(keep.Height(4f, 20f, 12f, 5f, 4f), Is.EqualTo(5f), "far from it the carriageway does");
            Assert.That(keep.Height(10f, 102f, 12f, 6f, float.MaxValue), Is.EqualTo(12f), "the abutment's shelf just past its end stays");
            Assert.That(keep.Height(10f, 110f, 12f, 6f, float.MaxValue), Is.EqualTo(6f), "under the bridge the other road may dig");
        }

        [Test]
        public void ABedGradedLastEndsItsSlopesAtThoseOfTheRoadsBesideIt()
        {
            // Own road 40 m to the side and 12 m up; the other's bed reaches to 8 m, its cutting rises 1:1.5 from there.
            var keep = new KeptBeds(Road(40f, 17f), 45f);
            keep.Add(Road(0f, 5f));
            Assert.That(keep.Height(38f, 50f, 5f, 17f, 2f), Is.EqualTo(17f), "its own bed is level");
            Assert.That(keep.Height(11f, 50f, 5f, 10f, 29f), Is.EqualTo(7f).Within(0.01f), "near the other road no higher than its cutting's side");
            Assert.That(keep.Height(11f, 50f, 8f, 10f, 29f), Is.EqualTo(8f), "nor is the ground there dug away");
            Assert.That(keep.Height(7.5f, 50f, 5f, 9f, 32.5f), Is.EqualTo(5f), "the other's bed stays");
            Assert.That(Beside(Road(40f, 17f), Road(0f, 5f)).Height(11f, 50f, 5f, 10f, 29f), Is.EqualTo(10f), "a road graded in its turn slopes as it did");
        }

        [Test]
        public void ABedGradedLastFillsNoWaterAndNothingPastItsEnds()
        {
            var keep = new KeptBeds(Road(0f, 5f), 45f) { Wet = (x, z) => x > 10f };
            Assert.That(keep.Height(9f, 50f, 0f, 4f, 9f), Is.EqualTo(4f), "its slope on dry ground");
            Assert.That(keep.Height(11f, 50f, 0f, 3f, 11f), Is.EqualTo(0f), "not into the water");
            Assert.That(keep.Height(11f, 50f, 8f, 6f, 11f), Is.EqualTo(6f), "where it may still be cut");
            Assert.That(keep.Height(0f, 110f, 0f, 3f, float.MaxValue), Is.EqualTo(0f), "nor under the bridge past its end");
        }

        [Test]
        public void TheGroundNeverRisesOverADeck()
        {
            KeptBeds keep = Beside(Road(20f, 15f), Road(0f, 10f, deck: true));
            Assert.That(keep.Height(0f, 50f, 4f, 13f, 20f), Is.EqualTo(10f), "the embankment stops at the deck");
            Assert.That(keep.Height(0f, 50f, 4f, 7f, 20f), Is.EqualTo(7f));
            Assert.That(keep.Height(0f, 50f, 14f, 15f, 20f), Is.EqualTo(15f), "ground that was over it already (a tunnel mapped as a bridge) is no concern of it");
        }

        [Test]
        public void TheSeamBetweenTwoRoadsInLineIsGradedByBoth()
        {
            KeptBeds.Strip first = Road(0f, 5f), second = Road(0f, 5f, from: 100f);
            KeptBeds gradingFirst = Beside(first, second), gradingSecond = Beside(second, first);
            Assert.That(gradingFirst.Height(0f, 100f, 9f, 5f, 0f), Is.EqualTo(5f), "right on the node");
            Assert.That(gradingSecond.Height(0f, 100f, 9f, 5f, 0f), Is.EqualTo(5f));
            Assert.That(gradingFirst.Height(0f, 101.5f, 9f, 5f, 0f), Is.EqualTo(5f), "a detail sample past its end");
            Assert.That(gradingSecond.Height(0f, 98.5f, 9f, 5f, 0f), Is.EqualTo(5f));
        }

        [Test]
        public void AtAnotherHeightTheRoadThatLeadsToABridgeLeavesTheOtherTheMiddleOfItsBed()
        {
            // #1238: beds overlapping by 4 m, the bridge's approach 7 m higher. Taking the whole overlap, it held the ground at its
            // own height up to the other road's centre line and past it, and that road was buried; or, the lower one leading to the
            // structure, the other stood in the air.
            KeptBeds.Strip plain = Road(0f, 5f), toBridge = Road(10f, 12f, link: true, bridgeAtEnd: true);
            KeptBeds gradingPlain = Beside(plain, toBridge), gradingBridge = Beside(toBridge, plain);
            Assert.That(gradingPlain.Height(3f, 95f, 12f, 5f, 3f), Is.EqualTo(5f), "the middle of the plain road's bed is its own");
            Assert.That(gradingBridge.Height(3f, 95f, 5f, 12f, 7f), Is.EqualTo(5f), "whichever is graded last");
            Assert.That(gradingPlain.Height(4f, 95f, 12f, 5f, 4f), Is.EqualTo(12f), "the rest of the overlap is still the approach's");

            // At one height the approach has all the overlap, as before.
            KeptBeds.Strip level = Road(10f, 5f, link: true, bridgeAtEnd: true);
            Assert.That(Beside(plain, level).Height(3f, 95f, 5.2f, 5f, 3f), Is.EqualTo(5.2f));
        }

        [Test]
        public void AtAnotherHeightANarrowRoadBesideAWideOneHasTheSideOfItsCentreLine()
        {
            // #1238, Campo Grande: a 4 m carriageway 3.5 m beside a 9 m one, 1.8 m lower. Its centre line lay further inside the wide
            // road's bed than its own, so that road had it, and the narrow one was graded at its height and buried.
            KeptBeds.Strip narrow = Road(0f, 98.4f, halfWidth: 4f), wide = Road(3.5f, 100.2f, halfWidth: 9f);
            KeptBeds gradingNarrow = Beside(narrow, wide), gradingWide = Beside(wide, narrow);
            Assert.That(gradingNarrow.Height(0f, 50f, 99.5f, 98.4f, 0f), Is.EqualTo(98.4f), "its centre line is its own");
            Assert.That(gradingWide.Height(0f, 50f, 98.4f, 100.2f, 3.5f), Is.EqualTo(98.4f), "whichever is graded last");
            Assert.That(gradingNarrow.Height(2.5f, 50f, 100.2f, 98.4f, 2.5f), Is.EqualTo(100.2f), "nearer the wide road's centre line the wide road has it");
            Assert.That(gradingWide.Height(2.5f, 50f, 98.4f, 100.2f, 1f), Is.EqualTo(100.2f));

            // At one height, the road the point lies further inside, as before.
            Assert.That(Beside(narrow, Road(3.5f, 98.5f, halfWidth: 9f)).Height(0f, 50f, 98.5f, 98.4f, 0f), Is.EqualTo(98.5f));
        }

        [Test]
        public void ARoadThatFollowsTheGroundLeavesItToOneWithHeightsOfItsOwn()
        {
            // #1238, Campo Grande: a slip road that sinks to a tunnel runs a metre beside the road on the ground it forks from,
            // metres apart in height. The road on the ground took the overlap, and the slip road stood in the air.
            KeptBeds.Strip slip = Road(0f, 70f, halfWidth: 4f), onGround = Road(1f, 74f, halfWidth: 4f, followsGround: true);
            KeptBeds gradingSlip = Beside(slip, onGround), gradingGround = Beside(onGround, slip);
            Assert.That(gradingSlip.Height(1f, 50f, 74f, 70f, 1f), Is.EqualTo(70f), "the slip road has even the other's centre line");
            Assert.That(gradingGround.Height(0f, 50f, 70f, 74f, 1f), Is.EqualTo(70f), "whichever is graded last");
            Assert.That(gradingGround.Height(6f, 50f, 70f, 74f, 5f), Is.EqualTo(74f), "past the slip road's bed the other has its own");

            // At one height the usual rules hold: each has the side of its own centre line it lies further inside.
            KeptBeds level = Beside(Road(1f, 70.2f, halfWidth: 4f, followsGround: true), slip);
            Assert.That(level.Height(1.2f, 50f, 70f, 70.2f, 0.2f), Is.EqualTo(70.2f));
        }
    }
}
