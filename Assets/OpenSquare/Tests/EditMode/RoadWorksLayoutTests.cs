using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>What stands at road works, and where (issue #730): the Unity-free layout.</summary>
    public class RoadWorksLayoutTests
    {
        static readonly LaneType[] k_Types = { LaneType.Sidewalk, LaneType.Driving, LaneType.Driving, LaneType.Sidewalk };
        static readonly LaneDirection[] k_Directions = { LaneDirection.Both, LaneDirection.Backward, LaneDirection.Forward, LaneDirection.Both };

        /// <summary>A street 100 m long: 2 m pavements and two lanes of 3 m, so its lanes reach 3 m either side of the centre line.</summary>
        static RoadWorksLayout Street(bool[] closed, bool leftHand = false, float length = 100f, float kmh = 50f) => RoadWorksLayout.Of(new RoadWorksLayout.Stretch
        {
            Widths = new[] { 2f, 3f, 3f, 2f }, Types = k_Types, Directions = k_Directions, Closed = closed, Length = length, SpeedLimit = kmh / 3.6f, LeftHand = leftHand,
        });

        static int Count(RoadWorksLayout layout, RoadWorksPropKind kind) => layout.Props.Count(p => p.Kind == kind);

        [Test]
        public void ConesMarkOffTheClosedLaneAndNothingStandsInTheOpenOne()
        {
            for (int phase = 0; phase < 2; phase++)
            {
                RoadWorksLayout layout = Street(RoadWorksRules.ClosedStrips(k_Types, k_Directions, phase));
                int side = phase == 0 ? -1 : 1; // the left half first
                Assert.That(Count(layout, RoadWorksPropKind.Cone), Is.GreaterThan(8));
                foreach (RoadWorksProp p in layout.Props.Where(p => p.Kind == RoadWorksPropKind.Cone || p.Kind == RoadWorksPropKind.Barrier))
                {
                    Assert.That(p.Across * side, Is.InRange(0f, 3f), $"phase {phase}: {p.Kind} at {p.Across}");
                    Assert.That(p.Along, Is.InRange(0f, 100f));
                }

                Assert.That(layout.Bands.Count, Is.EqualTo(2), "a pavement and a lane");
                Assert.That(layout.Bands.All(b => b.Left * side >= 0f && b.Right * side >= 0f), Is.True, "dug up on the closed side only");
                Assert.That(Count(layout, RoadWorksPropKind.PedestrianBarrier), Is.GreaterThan(30), "all along the closed pavement");
            }
        }

        [Test]
        public void TheClosedWayIsSignedNoEntryAndTheOpenOneWarnsOfWorks()
        {
            RoadWorksLayout layout = Street(new[] { true, true, false, false });
            RoadWorksProp warning = layout.Props.Single(p => p.Kind == RoadWorksPropKind.WorksSign);
            RoadWorksProp noEntry = layout.Props.Single(p => p.Kind == RoadWorksPropKind.NoEntrySign);
            Assert.That(warning.Along, Is.LessThan(5f), "forward traffic comes in at the start");
            Assert.That(warning.Facing, Is.EqualTo(-1), "facing it");
            Assert.That(warning.Across, Is.GreaterThan(3f), "on its right");
            Assert.That(noEntry.Along, Is.GreaterThan(95f));
            Assert.That(noEntry.Facing, Is.EqualTo(1));
            Assert.That(noEntry.Across, Is.LessThan(-3f));

            RoadWorksLayout left = Street(new[] { true, true, false, false }, leftHand: true);
            Assert.That(left.Props.Single(p => p.Kind == RoadWorksPropKind.WorksSign).Across, Is.LessThan(-3f), "on the left where traffic keeps left");
        }

        [Test]
        public void AClosedRoadHasBoardsAcrossBothEndsAndNoCones()
        {
            RoadWorksLayout layout = Street(null);
            Assert.That(Count(layout, RoadWorksPropKind.Cone), Is.EqualTo(0));
            Assert.That(Count(layout, RoadWorksPropKind.RoadClosedSign), Is.EqualTo(2));
            Assert.That(Count(layout, RoadWorksPropKind.WorksSign) + Count(layout, RoadWorksPropKind.NoEntrySign), Is.EqualTo(0));
            RoadWorksProp[] boards = layout.Props.Where(p => p.Kind == RoadWorksPropKind.Barrier).ToArray();
            Assert.That(boards.Count(p => p.Along < 10f), Is.EqualTo(3), "six metres of road, two a board");
            Assert.That(boards.Count(p => p.Along > 90f), Is.EqualTo(3));
        }

        [Test]
        public void TheTaperGrowsWithTheSpeedAndStaysWithinTheRoad()
        {
            Assert.That(RoadWorksLayout.Taper(3f, 50f / 3.6f, 1000f), Is.EqualTo(37.5f).Within(0.1f));
            Assert.That(RoadWorksLayout.Taper(3f, 100f / 3.6f, 1000f), Is.EqualTo(75f).Within(0.1f));
            Assert.That(RoadWorksLayout.Taper(3f, 100f / 3.6f, 80f), Is.EqualTo(20f).Within(0.01f), "a quarter of a short stretch");
            foreach (float length in new[] { 6f, 12f, 40f, 2000f })
            {
                RoadWorksLayout layout = Street(new[] { true, true, false, false }, length: length, kmh: 90f);
                Assert.That(layout.Props.All(p => p.Along >= 0f && p.Along <= length), Is.True, $"{length} m");
                Assert.That(layout.Props.Count, Is.LessThan(400), $"{length} m");
            }
        }

        [Test]
        public void AStretchTooShortForWorksOrWithNothingClosedStaysEmpty()
        {
            Assert.That(Street(null, length: 4f).Props, Is.Empty);
            Assert.That(Street(new bool[4]).Bands, Is.Empty);
            Assert.That(Street(new bool[4]).Props, Is.Empty);
            Assert.That(RoadWorksLayout.Of(null).Props, Is.Empty);
        }
    }
}
