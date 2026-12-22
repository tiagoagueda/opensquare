using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the station tool works out while a platform is drawn (#1389, plan P3): the side and metres along the track
    /// under the pointer, the stretch dragged, the width a platform starts at (the kind's preferred width) and the one
    /// the outer-edge handle gives, the verdict and reason of the stretch under the pointer (E3), the price by level,
    /// what a resize charges, which handle of a platform the pointer holds, and the swept deck the platform is drawn as.
    /// Plain .NET.
    /// </summary>
    public class PlatformDrawingTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();

        static CrossSection Railway(RailKind kind, int tracks = 2, float speedKmh = 100f)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(kind, tracks, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = speedKmh / 3.6f;
            return section;
        }

        /// <summary>A straight track along +x: its right is −z, its left +z.</summary>
        static PlatformTrack Straight(CrossSection section, float length = 300f, float rise = 0f) =>
            PlatformTrack.Of(Bezier3.Line(float3.zero, new float3(length, rise, 0f)), section);

        // ---- the pointer on the track ---------------------------------------------------------------------------

        [Test]
        public void ThePointerGivesTheSideAndTheMetresAlong()
        {
            PlatformTrack track = Straight(Railway(RailKind.Heavy));
            var left = new float3(120f, 0f, 8f);
            int side = PlatformGeometry.SideOf(track.Curve, left);
            Assert.That(side, Is.EqualTo(-1), "+z is left of a track running +x");
            Assert.That(PlatformGeometry.SideOf(track.Curve, new float3(120f, 0f, -8f)), Is.EqualTo(1));
            Assert.That(PlatformDrawing.Along(track, left), Is.EqualTo(120f).Within(0.2f));
            Assert.That(PlatformDrawing.Across(track.Curve, left, side), Is.EqualTo(8f).Within(0.01f), "measured towards its own side");
            Assert.That(PlatformDrawing.Across(track.Curve, left, -side), Is.EqualTo(-8f).Within(0.01f));
        }

        [Test]
        public void TheDragGivesAnOrderedStretchOnTheTrack()
        {
            Assert.That(PlatformDrawing.Span(200f, 80f, 300f), Is.EqualTo(new float2(80f, 200f)), "dragged backwards");
            Assert.That(PlatformDrawing.Span(250f, 400f, 300f), Is.EqualTo(new float2(250f, 300f)), "kept on the track");
            Assert.That(PlatformDrawing.Span(-5f, 30f, 300f), Is.EqualTo(new float2(0f, 30f)));
        }

        // ---- widths ---------------------------------------------------------------------------------------------

        [Test]
        public void APlatformStartsAtItsKindsPreferredWidth()
        {
            foreach (PlatformKind kind in new[] { PlatformKind.Heavy, PlatformKind.Metro, PlatformKind.Tram, PlatformKind.HighSpeed, PlatformKind.Maglev })
            {
                Limit limit = Rules.WidthLimit(kind, island: false, 100f);
                float start = PlatformDrawing.StartWidth(kind, 100f, rules: Rules);
                Assert.That(start, Is.GreaterThanOrEqualTo(limit.Preferred - 1e-3f), kind + ": at least the preferred width");
                Assert.That(start, Is.LessThan(limit.Preferred + PlatformDrawing.WidthStep + 1e-3f), kind + ": the preferred width, to the step");
                Assert.That(limit.Judge(start).IsOk, Is.True, kind + ": neither warned nor refused");
            }
        }

        [Test]
        public void TheOuterEdgeHandleGivesTheWidthFromTheEdgeToThePointer()
        {
            PlatformTrack track = Straight(Railway(RailKind.Heavy, 1));
            float edge = PlatformGeometry.EdgeOffset(track.Section, -1);
            Assert.That(PlatformDrawing.WidthTo(track.Curve, new float3(50f, 0f, edge + 4.23f), -1, edge), Is.EqualTo(4.3f).Within(1e-3f), "rounded up to 10 cm");
            Assert.That(PlatformDrawing.WidthTo(track.Curve, new float3(50f, 0f, edge - 3f), -1, edge), Is.EqualTo(PlatformDrawing.MinWidth), "never below the narrowest");
            Assert.That(PlatformDrawing.WidthTo(track.Curve, new float3(50f, 0f, edge + 90f), -1, edge), Is.EqualTo(PlatformDrawing.MaxWidth), "never past the widest");
            Assert.That(PlatformDrawing.SnapWidth(float.NaN), Is.EqualTo(PlatformDrawing.MinWidth));
        }

        [Test]
        public void TaperedEndsTakeTheirStripOffTheArea()
        {
            Assert.That(PlatformDrawing.MeanWidth(100f, 6f, 0f), Is.EqualTo(6f), "no taper");
            Assert.That(PlatformDrawing.MeanWidth(100f, 6f, 2f), Is.EqualTo(6f - 4f * 10f / 100f).Within(1e-4f), "two 10 m tapers from 6 to 2 m");
            Assert.That(PlatformDrawing.MeanWidth(100f, 6f, 8f), Is.EqualTo(6f), "an end wider than the middle is no taper");
        }

        // ---- the stretch under the pointer (E3) ------------------------------------------------------------------

        [Test]
        public void TheStretchUnderThePointerShowsItsOwnVerdictAndReason()
        {
            // A main line climbing at 8 %: refused where the pointer is; level track is fine.
            CrossSection section = Railway(RailKind.Heavy);
            var climb = Bezier3.Line(float3.zero, new float3(150f, 12f, 0f));
            PlatformTrack steep = PlatformTrack.Of(climb, section);
            float width = PlatformDrawing.StartWidth(PlatformKind.Heavy, steep.SpeedKmh, rules: Rules);
            PlatformPlan plan = PlatformPlan.Check(steep, 20f, 120f, -1, width, default, Rules);
            Judgement here = PlatformDrawing.AtCursor(plan, 70f);
            Assert.That(here.IsRefused, Is.True, "an 8 % grade is past a main line's platform limit: " + plan.Reason);
            Assert.That(PlatformDrawing.ReasonAt(plan, 70f), Is.EqualTo(PlatformPlan.TooSteep));

            PlatformPlan level = PlatformPlan.Check(Straight(section), 20f, 120f, -1, width, default, Rules);
            Assert.That(PlatformDrawing.AtCursor(level, 70f).IsOk, Is.True, level.Reason);
            Assert.That(PlatformDrawing.ReasonAt(level, 70f), Is.Empty);

            PlatformPlan narrow = PlatformPlan.Check(Straight(section), 20f, 120f, -1, 1f, default, Rules);
            Assert.That(PlatformDrawing.AtCursor(narrow, 30f).IsRefused, Is.True, "too narrow all along");
            Assert.That(PlatformDrawing.ReasonAt(narrow, 30f), Is.EqualTo(PlatformPlan.TooNarrow));
        }

        [Test]
        public void AnExemptPlatformsRefusalsShowAsWarnings()
        {
            CrossSection section = Railway(RailKind.Heavy);
            var plan = PlatformPlan.Check(Straight(section), 20f, 120f, -1, 1f, new PlatformOptions { Exempt = true }, Rules);
            Assert.That(plan.Allowed, Is.True);
            Assert.That(PlatformDrawing.AtCursor(plan, 50f).IsWarning, Is.True);
        }

        // ---- price ------------------------------------------------------------------------------------------------

        [Test]
        public void ThePriceGrowsWithLengthWidthAndLevel()
        {
            long surface = PlatformDrawing.PriceCents(100f, 4f, 0f, 550, StationLevel.Surface);
            Assert.That(surface, Is.GreaterThan(0));
            Assert.That(PlatformDrawing.PriceCents(200f, 4f, 0f, 550, StationLevel.Surface), Is.GreaterThan(surface));
            Assert.That(PlatformDrawing.PriceCents(100f, 6f, 0f, 550, StationLevel.Surface), Is.GreaterThan(surface));
            long elevated = PlatformDrawing.PriceCents(100f, 4f, 0f, 550, StationLevel.Elevated);
            long underground = PlatformDrawing.PriceCents(100f, 4f, 0f, 550, StationLevel.Underground);
            Assert.That(elevated, Is.GreaterThan(surface), "the viaduct is widened under it");
            Assert.That(underground, Is.GreaterThan(elevated), "a station box is dug for it");
            Assert.That(PlatformDrawing.PriceCents(100f, 4f, 0f, 550, StationLevel.Surface),
                Is.EqualTo(StationPricing.PlatformCents(100f, 4f, 550, StationLevel.Surface)), "as the costs lane prices a platform");
            Assert.That(PlatformDrawing.PriceCents(0f, 4f, 0f, 550, StationLevel.Surface), Is.Zero);
            Assert.That(PlatformDrawing.LevelOf(inTunnel: true, onStructure: true), Is.EqualTo(StationLevel.Underground));
            Assert.That(PlatformDrawing.LevelOf(inTunnel: false, onStructure: true), Is.EqualTo(StationLevel.Elevated));
            Assert.That(PlatformDrawing.LevelOf(inTunnel: false, onStructure: false), Is.EqualTo(StationLevel.Surface));
        }

        [Test]
        public void AResizeChargesOnlyWhatItAdds()
        {
            Assert.That(PlatformDrawing.ResizeCents(1_000_00, 1_500_00), Is.EqualTo(500_00));
            Assert.That(PlatformDrawing.ResizeCents(1_000_00, 800_00), Is.Zero, "smaller gives nothing back");
            Assert.That(PlatformDrawing.ResizeCents(0, 800_00), Is.EqualTo(800_00), "built free (the editor): the whole price");
        }

        // ---- handles ----------------------------------------------------------------------------------------------

        [Test]
        public void ThePointerHoldsTheOuterEdgeOrAnEnd()
        {
            const float from = 100f, to = 200f, edge = 1.7f, width = 5f;
            Assert.That(PlatformDrawing.HandleAt(150f, edge + width, from, to, edge, width), Is.EqualTo(PlatformHandle.Back), "on its outer edge");
            Assert.That(PlatformDrawing.HandleAt(150f, edge + width + 1f, from, to, edge, width), Is.EqualTo(PlatformHandle.Back), "just beyond it");
            Assert.That(PlatformDrawing.HandleAt(101f, edge + 2f, from, to, edge, width), Is.EqualTo(PlatformHandle.Start));
            Assert.That(PlatformDrawing.HandleAt(198f, edge + 2f, from, to, edge, width), Is.EqualTo(PlatformHandle.End));
            Assert.That(PlatformDrawing.HandleAt(150f, edge + 2f, from, to, edge, width), Is.EqualTo(PlatformHandle.None), "the middle of the deck");
            Assert.That(PlatformDrawing.HandleAt(150f, -4f, from, to, edge, width), Is.EqualTo(PlatformHandle.None), "the other side of the track");
            Assert.That(PlatformDrawing.HandleAt(260f, edge + width, from, to, edge, width), Is.EqualTo(PlatformHandle.None), "far past its end");
        }

        // ---- heights ----------------------------------------------------------------------------------------------

        [Test]
        public void HeightsComeFromTheRegionOrTheVehicle()
        {
            int[] heavy = PlatformDrawing.Heights(PlatformKind.Heavy, Rules);
            Assert.That(heavy.Length, Is.GreaterThan(0));
            Assert.That(heavy, Has.Member(PlatformDrawing.StartHeight(PlatformKind.Heavy, Rules)));
            Assert.That(PlatformDrawing.Heights(PlatformKind.Maglev, Rules), Is.Empty, "a maglev's platform is at its cars' floor");
            Assert.That(PlatformDrawing.StartHeight(PlatformKind.Maglev, Rules), Is.Zero);
        }

        // ---- the swept deck ---------------------------------------------------------------------------------------

        static void Lines(PlatformTrack track, float from, float to, int side, float width, float rise, List<float3> edge, List<float3> back) =>
            PlatformGeometry.Lines(track.Curve, track.Arc, from, to, side, PlatformGeometry.EdgeOffset(track.Section, side), width, 0f, rise, edge, back, null);

        [Test]
        public void TheDeckFacesUpAndItsSidesFaceOutOnEitherSide()
        {
            PlatformTrack track = Straight(Railway(RailKind.Heavy, 1));
            foreach (int side in new[] { -1, 1 })
            {
                var edge = new List<float3>();
                var back = new List<float3>();
                Lines(track, 50f, 150f, side, 4f, 0.55f, edge, back);
                var sweep = new PlatformSweep();
                sweep.Add(edge, back, 0.85f);
                Assert.That(sweep.Triangles[PlatformSweep.Concrete].Count, Is.GreaterThan(0));
                Assert.That(sweep.Triangles[PlatformSweep.Coping].Count, Is.GreaterThan(0), "the coping strip along the edge");
                Assert.That(sweep.Vertices.Count, Is.EqualTo(sweep.Normals.Count));
                for (int b = 0; b < sweep.Buckets; b++)
                {
                    List<int> t = sweep.Triangles[b];
                    Assert.That(t.Count % 3, Is.Zero);
                    for (int i = 0; i < t.Count; i += 3)
                    {
                        Assert.That(sweep.Faces(t[i], t[i + 1], t[i + 2], sweep.Normals[t[i]]), Is.True, $"side {side}: every face is wound towards its normal");
                    }
                }

                // The top is at the platform's height; the sides reach down below the rails.
                float top = float.NegativeInfinity, bottom = float.PositiveInfinity;
                foreach (float3 v in sweep.Vertices)
                {
                    top = math.max(top, v.y);
                    bottom = math.min(bottom, v.y);
                }

                Assert.That(top, Is.EqualTo(0.55f).Within(1e-4f));
                Assert.That(bottom, Is.EqualTo(0.55f - 0.85f).Within(1e-4f));

                // The edge face looks at the track.
                bool towardsTrack = false;
                for (int i = 0; i < sweep.Normals.Count; i++)
                {
                    towardsTrack |= math.abs(sweep.Normals[i].z) > 0.9f && math.sign(sweep.Normals[i].z) == side && sweep.Vertices[i].y < 0f
                        && math.abs(math.abs(sweep.Vertices[i].z) - math.abs(edge[0].z)) < 1e-3f;
                }

                Assert.That(towardsTrack, Is.True, $"side {side}: the edge face looks back at the track");
            }
        }

        [Test]
        public void APreviewColoursEachStretchByItsBucket()
        {
            PlatformTrack track = Straight(Railway(RailKind.Heavy, 1));
            var edge = new List<float3>();
            var back = new List<float3>();
            Lines(track, 0f, 40f, -1, 4f, 0.55f, edge, back);
            var sweep = new PlatformSweep(3);
            int stretches = edge.Count - 1;
            sweep.Add(edge, back, 0.1f, i => i < stretches / 2 ? 0 : 2);
            Assert.That(sweep.Triangles[0].Count, Is.GreaterThan(0));
            Assert.That(sweep.Triangles[1].Count, Is.Zero, "no bucket but those given");
            Assert.That(sweep.Triangles[2].Count, Is.GreaterThan(0));
        }
    }
}
