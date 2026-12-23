using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// What the cuts leave of a road's surface (#1238, <see cref="MotorwayRibbons.BareStretches()"/>). A road is cut where another
    /// road's surface lies over it; cut where none does, it is not drawn and the ground shows through it, with every route
    /// whole and its heights sound, so nothing else finds it.
    /// </summary>
    [TestFixture]
    public class DrawnSurfaceFixtureTests
    {
        /// <summary>
        /// The measure itself, on the middle third of a plain carriageway: a cut across all its lanes with nothing else
        /// there is a stretch as long as the cut; one that leaves a lane's width is none; nor is one shorter than the least.
        /// </summary>
        [Test]
        public void ACutAcrossARoadsLanesWithNothingElseThereIsABareStretch()
        {
            ImportedJunction j = ImportedJunction.Of("lanegain-a1-vila-franca");
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(j, out _);
            Assert.That(ribbons.BareStretches(), Is.Empty, "the clip as it is");

            // The longest piece that is laid: its middle third.
            int piece = -1;
            for (int i = 0; i < ribbons.Pieces.Count; i++)
            {
                if (ribbons.Ribbons[i] == null || ribbons.Within(i) || ribbons.Pieces[i].Fixed) continue;
                if (piece < 0 || ribbons.Pieces[i].Length > ribbons.Pieces[piece].Length) piece = i;
            }

            Assert.That(piece, Is.GreaterThanOrEqualTo(0));
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            float length = ribbons.Pieces[piece].Length;
            Assert.That(length, Is.GreaterThan(45f), "room for the cut far from both ends");
            float2 lanes = LaneTaper.DrivingEdges(ribbons.Pieces[piece].Section);
            int n = r.From.Length, from = n / 3, to = 2 * n / 3;

            // The kept side of a cut is to its right looking along it: one along a line `across` metres from the road's
            // middle, with the sign turned, cuts what lies to its right.
            MotorwayRibbons.Cut Along(float across, int first, int last)
            {
                var points = new List<float2>();
                for (int k = first; k <= last; k++) points.Add(r.Lay(r.From[k] + r.FromRight[k] * across));
                return new MotorwayRibbons.Cut { Points = points.ToArray(), Sign = -1f, Before = false };
            }

            float cutLength = 0f;
            for (int k = from + 1; k <= to; k++) cutLength += math.distance(r.From[k - 1], r.From[k]);

            r.Cuts.Add(Along(lanes.x - 0.25f, from, to));
            List<MotorwayRibbons.BareStretch> bare = ribbons.BareStretches();
            Assert.That(bare.Count, Is.EqualTo(1), "all the lanes cut away for a third of the piece");
            Assert.That(bare[0].Piece, Is.EqualTo(piece));
            Assert.That(bare[0].Length, Is.EqualTo(cutLength).Within(2f * MotorwayRibbons.Step));
            Assert.That(bare[0].Width, Is.EqualTo(lanes.y - lanes.x).Within(0.6f));
            Assert.That(math.distance(bare[0].At, r.Lay(r.From[n / 2])), Is.LessThan(cutLength));

            // A lane's width left: the road is narrower there, not gone.
            r.Cuts.Clear();
            r.Cuts.Add(Along(lanes.x + 3.5f, from, to));
            Assert.That(ribbons.BareStretches(), Is.Empty, "3.5 m of lanes left");

            // Less than the least left, but too short to count.
            r.Cuts.Clear();
            int few = math.max(1, (int)(2f * (n - 1) / length));
            r.Cuts.Add(Along(lanes.x - 0.25f, n / 2, n / 2 + few));
            Assert.That(ribbons.BareStretches(), Is.Empty, "a cut of some 2 m along");
        }
    }
}
