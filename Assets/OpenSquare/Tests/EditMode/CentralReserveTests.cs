using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>The central reserve between close parallel carriageways (#1253, #1206, #1207): the pairing and the strip's outline.</summary>
    public class CentralReserveTests
    {
        const float Half = 3.5f;

        /// <summary>A carriageway along z (north), at x, from z0 to z1, a vertex every 5 m; going south when z1 is below z0.</summary>
        static CentralReserve.Carriageway Along(long id, float x, float z0, float z1, string name = "A1", float half = Half)
        {
            int n = (int)(System.Math.Abs(z1 - z0) / 5f) + 1;
            var line = new Vector3[n + 1];
            for (int i = 0; i <= n; i++) line[i] = new Vector3(x, 10f, z0 + (z1 - z0) * i / n);
            return new CentralReserve.Carriageway { Id = id, Name = name, HalfWidth = half, Line = line };
        }

        static List<CentralReserve.Section> Find(params CentralReserve.Carriageway[] roads) => CentralReserve.Find(roads);

        [Test]
        public void OppositeCarriagewaysSideBySidePair()
        {
            // Centre lines 17 m apart: edges 10 m apart.
            List<CentralReserve.Section> s = Find(Along(1, 0, 0, 200), Along(2, 17, 200, 0));
            Assert.AreEqual(1, s.Count);
            Assert.AreEqual(1L, s[0].First);
            Assert.AreEqual(2L, s[0].Second);
            Assert.AreEqual(200f, s[0].Length, 1f);
        }

        [Test]
        public void TheReservesEdgesMeetBothCarriageways()
        {
            // Centre lines 10 m apart: edges 3 m apart.
            CentralReserve.Section s = Find(Along(1, 0, 0, 100), Along(2, 10, 100, 0))[0];
            foreach (CentralReserve.Sample p in s.Samples)
            {
                Assert.AreEqual(Half, p.Left.X, 1e-3f, "first edge is its carriageway's inner edge");
                Assert.AreEqual(10f - Half, p.Right.X, 1e-3f, "second edge is the other carriageway's inner edge");
                Assert.AreEqual(3f, p.Gap, 1e-3f);
                Assert.AreEqual(p.Left.Z, p.Right.Z, 1e-3f, "straight across");
            }
        }

        [Test]
        public void TheEdgesTakeTheirRoadsHeights()
        {
            CentralReserve.Carriageway a = Along(1, 0, 0, 100), b = Along(2, 17, 100, 0);
            for (int i = 0; i < b.Line.Length; i++) b.Line[i].Y = 14f;
            CentralReserve.Sample p = Find(a, b)[0].Samples[3];
            Assert.AreEqual(10f, p.Left.Y, 1e-3f);
            Assert.AreEqual(14f, p.Right.Y, 1e-3f);
            (float Across, float Y)[] cross = CentralReserve.Cross(p, CentralReserve.ProfileFor(p.Gap, false));
            Assert.AreEqual(10f, cross[0].Y, 1e-3f);
            Assert.AreEqual(14f, cross[cross.Length - 1].Y, 1e-3f);
            Assert.AreEqual(p.Gap, cross[cross.Length - 1].Across, 1e-3f);
        }

        [Test]
        public void SameDirectionDoesNotPair() =>
            Assert.IsEmpty(Find(Along(1, 0, 0, 200), Along(2, 17, 0, 200)));

        [Test]
        public void DifferentNamesDoNotPair() =>
            Assert.IsEmpty(Find(Along(1, 0, 0, 200, "A1"), Along(2, 17, 200, 0, "A2")));

        [Test]
        public void TwoUnnamedCarriagewaysPair() =>
            Assert.AreEqual(1, Find(Along(1, 0, 0, 200, ""), Along(2, 17, 200, 0, "")).Count);

        [Test]
        public void TooFarApartDoesNotPair() =>
            Assert.IsEmpty(Find(Along(1, 0, 0, 200), Along(2, 7f + 16f, 200, 0)));

        [Test]
        public void TouchingCarriagewaysHaveNoReserve() =>
            Assert.IsEmpty(Find(Along(1, 0, 0, 200), Along(2, 7.2f, 200, 0)));

        [Test]
        public void ACrossingRoadDoesNotPair()
        {
            var cross = new CentralReserve.Carriageway { Id = 2, Name = "A1", HalfWidth = Half, Line = new[] { new Vector3(-100, 10, 100), new Vector3(100, 10, 100) } };
            Assert.IsEmpty(Find(Along(1, 0, 0, 200), cross));
        }

        [Test]
        public void AShortOverlapDoesNotPair() =>
            Assert.IsEmpty(Find(Along(1, 0, 0, 200), Along(2, 17, 108, 100)));

        [Test]
        public void TheReserveEndsWhereTheCarriagewaysPartAndThatEndIsSquare()
        {
            // The second one leaves at z = 100, swinging away to the east (a junction's slip).
            var line = new List<Vector3>();
            for (float z = 200; z >= 100; z -= 5) line.Add(new Vector3(17, 10, z));
            for (int k = 1; k <= 12; k++) line.Add(new Vector3(17 + k * 5, 10, 100 - k * 8));
            var b = new CentralReserve.Carriageway { Id = 2, Name = "A1", HalfWidth = Half, Line = line.ToArray() };
            List<CentralReserve.Section> s = Find(Along(1, 0, 0, 200), b);
            Assert.AreEqual(1, s.Count);
            CentralReserve.Sample last = s[0].Samples[s[0].Samples.Count - 1];
            Assert.LessOrEqual(last.Gap, CentralReserve.MaxGapMetres + 1e-3f);
            Assert.AreEqual(last.Left.Z, last.Right.Z, 0.5f, "square across the gap at its end");
            Assert.Greater(last.Left.Z, 60f, "it did not run on into the parting");
        }

        [Test]
        public void ABridgeIsADeckOnlyWhereBothAreOnIt()
        {
            CentralReserve.Carriageway a = Along(1, 0, 0, 100), b = Along(2, 17, 100, 0);
            a.Deck = new bool[a.Line.Length];
            b.Deck = new bool[b.Line.Length];
            for (int i = 0; i < a.Deck.Length; i++) a.Deck[i] = true;
            Assert.IsFalse(Find(a, b)[0].Samples[2].Deck, "only one is on a structure");
            for (int i = 0; i < b.Deck.Length; i++) b.Deck[i] = true;
            Assert.IsTrue(Find(a, b)[0].Samples[2].Deck);
        }

        [Test]
        public void ATunnelIsLeftOut()
        {
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, 17, 200, 0);
            a.Hidden = new bool[a.Line.Length];
            for (int i = 0; i < a.Hidden.Length; i++) a.Hidden[i] = i >= 10 && i <= 30;
            List<CentralReserve.Section> s = Find(a, b);
            Assert.AreEqual(2, s.Count);
            Assert.Less(s[0].Samples[s[0].Samples.Count - 1].Left.Z, s[1].Samples[0].Left.Z);
            Assert.Greater(s[1].Samples[0].Left.Z - s[0].Samples[s[0].Samples.Count - 1].Left.Z, 50f);
        }

        [Test]
        public void TheOrderOfTheInputDoesNotChangeTheAnswer()
        {
            CentralReserve.Carriageway a = Along(1, 0, 0, 100), b = Along(2, 17, 100, 0), c = Along(3, 34, 0, 100), d = Along(4, 120, 0, 100);
            List<CentralReserve.Section> one = Find(a, b, c, d), two = Find(d, c, b, a);
            Assert.AreEqual(one.Count, two.Count);
            for (int i = 0; i < one.Count; i++)
            {
                Assert.AreEqual(one[i].First, two[i].First);
                Assert.AreEqual(one[i].Second, two[i].Second);
                Assert.AreEqual(one[i].Samples.Count, two[i].Samples.Count);
                Assert.AreEqual(one[i].Samples[0].Left, two[i].Samples[0].Left);
            }

            Assert.AreEqual(2, one.Count, "1-2 and 2-3 (centre lines 17 m apart each way)");
        }

        [Test]
        public void ANarrowGapGetsOneBarrierFillingIt()
        {
            CentralReserve.Profile p = CentralReserve.ProfileFor(0.5f, false);
            Assert.AreEqual(1, p.Barriers);
            Assert.AreEqual(0.5f, p.BarrierWidth, 1e-4f);
            Assert.AreEqual(CentralReserve.Surface.Paved, p.Surface);
        }

        [Test]
        public void AMediumGapGetsACentralBarrierOnPaving()
        {
            CentralReserve.Profile p = CentralReserve.ProfileFor(3f, false);
            Assert.AreEqual(1, p.Barriers);
            Assert.AreEqual(1.5f, p.Barrier0, 1e-4f);
            Assert.AreEqual(CentralReserve.ConcreteWidth, p.BarrierWidth, 1e-4f);
        }

        [Test]
        public void AWideGapGetsAGradedVergeAndARailAlongEachEdge()
        {
            CentralReserve.Profile p = CentralReserve.ProfileFor(10f, false);
            Assert.AreEqual(CentralReserve.Surface.Verge, p.Surface);
            Assert.AreEqual(2, p.Barriers);
            Assert.AreEqual(CentralReserve.RailInset, p.Barrier0, 1e-4f);
            Assert.AreEqual(10f - CentralReserve.RailInset, p.Barrier1, 1e-4f);
            Assert.Greater(p.Dip, 0f);
            var s = new CentralReserve.Sample { Left = new Vector3(0, 10, 0), Right = new Vector3(10, 12, 0) };
            (float Across, float Y)[] cross = CentralReserve.Cross(s, p);
            Assert.AreEqual(3, cross.Length);
            Assert.Less(cross[1].Y, 11f, "the middle lies below the line between the edges");
        }

        [Test]
        public void ADeckIsAlwaysPavedAndFlat()
        {
            CentralReserve.Profile p = CentralReserve.ProfileFor(10f, true);
            Assert.AreEqual(CentralReserve.Surface.Paved, p.Surface);
            Assert.AreEqual(0f, p.Dip);
            Assert.AreEqual(1, CentralReserve.ProfileFor(7f, true).Barriers);
        }
    }
}
