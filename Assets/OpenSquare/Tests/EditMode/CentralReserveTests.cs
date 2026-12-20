using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>The central reserve between close parallel carriageways (#1253, #1206, #1207): the pairing and the strip's outline.</summary>
    public class CentralReserveTests
    {
        const float Half = 3.5f, Margin = CentralReserve.EdgeMargin;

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
                Assert.AreEqual(Half + Margin, p.Left.X, 1e-3f, "first edge is its carriageway's inner edge, less the margin");
                Assert.AreEqual(10f - Half - Margin, p.Right.X, 1e-3f, "second edge is the other carriageway's inner edge, less the margin");
                Assert.AreEqual(3f - 2f * Margin, p.Gap, 1e-3f);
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
        public void WhereOneCarriagewayClimbsAwayNoLoosePieceIsLeft()
        {
            // As at Lumiar (#1238): the second climbs past the height a reserve still spans, dips under it for 20 m, and climbs on.
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, 10, 200, 0);
            for (int i = 0; i < b.Line.Length; i++)
            {
                float z = b.Line[i].Z;
                b.Line[i].Y = 10f + (z < 100f ? z * 0.048f : z > 119f && z < 141f ? 4.2f : 5.5f);
            }

            List<CentralReserve.Section> s = Find(a, b);
            Assert.AreEqual(1, s.Count, "one stretch, and no piece on its own beyond its end");
            Assert.Less(s[0].Samples[s[0].Samples.Count - 1].Left.Z, 100f);
            Assert.Greater(s[0].Length, 80f);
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

        // ------------------------------------------------------------ bounded by what is drawn (#1238, wave 5)

        /// <summary>A carriageway whose line is given point by point.</summary>
        static CentralReserve.Carriageway Road(long id, float half, long from, long to, params (float X, float Z)[] points)
        {
            var line = new List<Vector3>();
            for (int i = 0; i + 1 < points.Length; i++)
            {
                var a = new Vector3(points[i].X, 10f, points[i].Z);
                var b = new Vector3(points[i + 1].X, 10f, points[i + 1].Z);
                int n = System.Math.Max(1, (int)System.Math.Ceiling(Vector3.Distance(a, b) / 5f));
                for (int k = i == 0 ? 0 : 1; k <= n; k++) line.Add(Vector3.Lerp(a, b, k / (float)n));
            }

            return new CentralReserve.Carriageway { Id = id, Name = "A1", HalfWidth = half, FromNode = from, ToNode = to, Line = line.ToArray() };
        }

        /// <summary>A surface between two edges given as x at each z.</summary>
        static void Surface(DrawnSurfaces drawn, long owner, float z0, float z1, System.Func<float, float> left, System.Func<float, float> right)
        {
            var points = new List<Vector3>();
            int n = System.Math.Max(1, (int)((z1 - z0) / 3f));
            for (int i = 0; i < n; i++)
            {
                float a = z0 + (z1 - z0) * i / n, b = z0 + (z1 - z0) * (i + 1) / n;
                Vector3 la = new Vector3(left(a), 10f, a), ra = new Vector3(right(a), 10f, a), lb = new Vector3(left(b), 10f, b), rb = new Vector3(right(b), 10f, b);
                points.AddRange(new[] { la, rb, ra, la, lb, rb });
            }

            drawn.AddTriangles(owner, points);
        }

        /// <summary>No part of any strip, along every slice and across it, lies over a drawn surface.</summary>
        static void AssertClear(List<CentralReserve.Section> sections, DrawnSurfaces drawn)
        {
            var spans = new List<DrawnSurfaces.Span>();
            foreach (CentralReserve.Section s in sections)
            {
                for (int k = 0; k + 1 < s.Samples.Count; k++)
                {
                    CentralReserve.Sample a = s.Samples[k], b = s.Samples[k + 1];
                    if (Thin(a, b)) continue;
                    for (int j = 0; j <= 4; j++)
                    {
                        Vector3 l = Vector3.Lerp(a.Left, b.Left, j / 4f), r = Vector3.Lerp(a.Right, b.Right, j / 4f);
                        drawn.Cross(new Vector2(l.X, l.Z), new Vector2(r.X, r.Z), spans);
                        foreach (DrawnSurfaces.Span span in spans)
                        {
                            if (System.Math.Abs(span.FromY - l.Y) > CentralReserve.LevelMetres) continue;
                            Assert.Less(span.To - span.From, 0.02f, $"the strip {s.First}-{s.Second} lies over {span.Owner} near {l}");
                        }
                    }
                }
            }
        }

        /// <summary>A step square across: both cross-sections on one line, so nothing is drawn between them.</summary>
        static bool Thin(CentralReserve.Sample a, CentralReserve.Sample b)
        {
            Vector3 across = Vector3.Normalize(a.Right - a.Left);
            float Off(Vector3 p) => System.Math.Abs((p.X - a.Left.X) * across.Z - (p.Z - a.Left.Z) * across.X);
            return Off(b.Left) < 0.01f && Off(b.Right) < 0.01f;
        }

        static CentralReserve.Section Only(List<CentralReserve.Section> s)
        {
            Assert.AreEqual(1, s.Count);
            return s[0];
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void AThirdCarriagewayInTheGapIsNotPairedAcross(float mirror)
        {
            // Sacavem 27 to 44 (box sacavem-a1-ic2): 1 against 2 is 2 m off; 3, going 2's way beyond it, is within 15 m of 1 too, with 2 between them.
            CentralReserve.Carriageway near = Road(2, Half, -1, -1, (9f * mirror, 200f), (9f * mirror, 0f));
            CentralReserve.Carriageway beyond = Road(3, Half, -1, -1, (17f * mirror, 200f), (17f * mirror, 0f));
            CentralReserve.Section s = Only(Find(Along(1, 0, 0, 200), near, beyond));
            Assert.AreEqual(2L, s.Second);
            foreach (CentralReserve.Sample p in s.Samples) Assert.AreEqual(2f - 2f * Margin, p.Gap, 1e-3f);
        }

        [Test]
        public void TheStripFollowsTheDrawnEdgeOfAWideningRoad()
        {
            // 2 is drawn 3.5 m wider towards 1 from z 80 to 120, though its nominal width says nothing of it.
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, 17, 200, 0);
            float Inner(float z) => 17f - Half - 3.5f * System.Math.Max(0f, System.Math.Min(1f, (z - 80f) / 40f));
            var drawn = new DrawnSurfaces();
            drawn.AddRibbon(1, a.Line, Half);
            Surface(drawn, 2, 0f, 200f, Inner, _ => 17f + Half);
            List<CentralReserve.Section> found = CentralReserve.Find(new[] { a, b }, drawn);
            CentralReserve.Section s = Only(found);
            foreach (CentralReserve.Sample p in s.Samples) Assert.AreEqual(Inner(p.Right.Z) - Margin, p.Right.X, 0.1f, "on the drawn edge");
            AssertClear(found, drawn);
        }

        [Test]
        public void WhereAnEdgeStepsTheStripStepsWithItAndDoesNotCutTheCorner()
        {
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, 17, 200, 0);
            var drawn = new DrawnSurfaces();
            drawn.AddRibbon(1, a.Line, Half);
            Surface(drawn, 2, 0f, 101f, _ => 17f - Half, _ => 17f + Half);
            Surface(drawn, 2, 101f, 200f, _ => 10f, _ => 17f + Half);
            List<CentralReserve.Section> found = CentralReserve.Find(new[] { a, b }, drawn);
            Assert.AreEqual(200f, Only(found).Length, 0.5f, "it runs on through the step");
            AssertClear(found, drawn);
        }

        [Test]
        public void ASlipRoadInTheGapEndsTheStripOnBothSidesOfIt()
        {
            // A slip road comes into the gap at z 80 and leaves it at 120, crossing it.
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, 17, 200, 0);
            CentralReserve.Carriageway slip = Road(3, 2f, -1, -1, (2f, 80f), (15f, 120f));
            slip.Link = true;
            slip.Name = "slip";
            var drawn = new DrawnSurfaces();
            foreach (CentralReserve.Carriageway r in new[] { a, b, slip }) drawn.AddRibbon(r.Id, r.Line, r.HalfWidth);
            List<CentralReserve.Section> found = CentralReserve.Find(new[] { a, b, slip }, drawn);
            Assert.AreEqual(2, found.Count);
            foreach (CentralReserve.Section s in found)
            {
                CentralReserve.Sample first = s.Samples[0], last = s.Samples[s.Samples.Count - 1];
                Assert.AreEqual(first.Left.Z, first.Right.Z, 1e-2f, "square at its start");
                Assert.AreEqual(last.Left.Z, last.Right.Z, 1e-2f, "square at its end");
            }

            AssertClear(found, drawn);
        }

        [Test]
        public void ARoadOverTheGapOnABridgeDoesNotEndTheStrip()
        {
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, 17, 200, 0);
            var drawn = new DrawnSurfaces();
            drawn.AddRibbon(1, a.Line, Half);
            drawn.AddRibbon(2, b.Line, Half);
            drawn.AddRibbon(9, new[] { new Vector3(-50, 17, 100), new Vector3(60, 17, 100) }, 6f);
            Assert.AreEqual(200f, Only(CentralReserve.Find(new[] { a, b }, drawn)).Length, 0.5f);
        }

        [Test]
        public void TheStripEndsSquareWhereTheGapCloses()
        {
            // 2 comes in from 3.5 m off to overlapping 1.
            CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Road(2, Half, -1, -1, (6f, 200f), (10.5f, 0f));
            var drawn = new DrawnSurfaces();
            drawn.AddRibbon(1, a.Line, Half);
            drawn.AddRibbon(2, b.Line, Half);
            List<CentralReserve.Section> found = CentralReserve.Find(new[] { a, b }, drawn);
            CentralReserve.Section s = Only(found);
            CentralReserve.Sample last = s.Samples[s.Samples.Count - 1];
            Assert.AreEqual(last.Left.Z, last.Right.Z, 1e-2f);
            Assert.AreEqual(CentralReserve.MinGapMetres - 2f * Margin, last.Gap, 0.05f, "as far as the least gap");
            AssertClear(found, drawn);
        }

        [Test]
        public void TheStripRunsOnThroughAPlainJoin()
        {
            // Each carriageway in two pieces, joined at nodes some way from each other; the joins' plates are the nodes'.
            CentralReserve.Carriageway a0 = Road(1, Half, 10, 11, (0f, 0f), (0f, 90f)), a1 = Road(2, Half, 11, 12, (0f, 90f), (0f, 200f));
            CentralReserve.Carriageway b0 = Road(3, Half, 20, 21, (12f, 200f), (12f, 110f)), b1 = Road(4, Half, 21, 22, (12f, 110f), (12f, 0f));
            var drawn = new DrawnSurfaces();
            Surface(drawn, 1, 0f, 84f, _ => -Half, _ => Half);
            Surface(drawn, CentralReserve.NodeOwner(11), 84f, 96f, _ => -Half, _ => Half);
            Surface(drawn, 2, 96f, 200f, _ => -Half, _ => Half);
            Surface(drawn, 3, 115f, 200f, _ => 12f - Half, _ => 12f + Half);
            Surface(drawn, CentralReserve.NodeOwner(21), 105f, 115f, _ => 12f - Half, _ => 12f + Half);
            Surface(drawn, 4, 0f, 105f, _ => 12f - Half, _ => 12f + Half);
            CentralReserve.Section s = Only(CentralReserve.Find(new[] { a0, a1, b0, b1 }, drawn));
            Assert.AreEqual(200f, s.Length, 0.5f);
            Assert.AreEqual(1L, s.First);
            Assert.AreEqual(3L, s.Second);
        }

        [Test]
        public void TheStripRunsOnPastASlipRoadOnTheOuterSide()
        {
            CentralReserve.Carriageway a0 = Road(1, Half, 10, 11, (0f, 0f), (0f, 100f)), a1 = Road(2, Half, 11, 12, (0f, 100f), (0f, 200f));
            CentralReserve.Carriageway slip = Road(3, 2f, 11, 13, (0f, 100f), (-20f, 200f));
            slip.Link = true;
            slip.Name = "slip";
            List<CentralReserve.Section> found = Find(a0, a1, slip, Along(4, 12, 200, 0));
            Assert.AreEqual(200f, Only(found).Length, 0.5f);
        }

        [Test]
        public void ALoopAndTheRampRoundItHaveNoReserveButTwoRampsCloseBesideHaveOne()
        {
            foreach (bool close in new[] { false, true })
            {
                CentralReserve.Carriageway a = Along(1, 0, 0, 200), b = Along(2, close ? 9f : 17f, 200, 0);
                a.Link = b.Link = true;
                Assert.AreEqual(close ? 1 : 0, Find(a, b).Count);
            }
        }

        [Test]
        public void AStripAboutFourMetresWideIsMadeOneWayThroughout()
        {
            // The gap wavers between 3.7 and 4.3 m.
            var points = new List<(float X, float Z)>();
            for (int k = 0; k <= 20; k++) points.Add((11.2f + (k % 2 == 0 ? 0.3f : -0.3f), 200f - 10f * k));
            CentralReserve.Section s = Only(Find(Along(1, 0, 0, 200), Road(2, Half, -1, -1, points.ToArray())));
            Assert.AreEqual(200f, s.Length, 1f);
        }

        [Test]
        public void TheStripLiesOnGroundHigherThanTheRoads()
        {
            var s = new CentralReserve.Sample { Left = new Vector3(0, 10, 0), Right = new Vector3(10, 10, 0) };
            CentralReserve.Profile p = CentralReserve.ProfileFor(10f, false);
            (float Across, float Y)[] cross = CentralReserve.Cross(s, p, (x, z) => x > 3f && x < 7f ? 11f : 5f);
            Assert.AreEqual(11f + CentralReserve.GroundLift, CentralReserve.HeightAt(cross, 5f), 1e-3f);
            Assert.AreEqual(10f, CentralReserve.HeightAt(cross, 0f), 1e-3f);
            Assert.AreEqual(10f, CentralReserve.HeightAt(cross, 10f), 1e-3f);
        }
    }
}
