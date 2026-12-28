using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;

namespace OpenSquare.Tests
{
    /// <summary>The forms of a bridge's piers, the edges of its deck and the tiles of its masonry (#1765).</summary>
    public class BridgePiersTests
    {
        static IEnumerable<BridgePierForm> Forms => ((BridgePierForm[])Enum.GetValues(typeof(BridgePierForm))).Where(f => f != BridgePierForm.Auto);

        [TestCaseSource(nameof(Forms))]
        public void APierStandsOnTheGroundAndReachesUnderTheOuterBeams(BridgePierForm form)
        {
            foreach (float height in new[] { 1f, 4f, 8f, 25f, 80f })
            {
                foreach (float half in new[] { 1.5f, 6f, 10f, 18f })
                {
                    var brief = new PierBrief(half, height, 0.8f);
                    var shape = new PierShape();
                    BridgePiers.Shape(form, brief, shape);
                    string what = $"{form}, {height} m high, {half * 2f} m wide";
                    Assert.That(shape.Parts.Min(p => p.Bottom.Y), Is.EqualTo(0f), what);
                    Assert.That(shape.Parts.Max(p => p.Top.Y), Is.EqualTo(height).Within(1e-3f), what);
                    float head = shape.Parts.Where(p => p.Top.Y > height - 1e-3f).Max(p => p.Top.X + p.TopHalf.X);
                    Assert.That(head, Is.GreaterThanOrEqualTo(BridgePiers.HeadShare * half - 1e-3f), what);
                    foreach (PierPart p in shape.Parts)
                    {
                        Assert.That(p.Top.Y, Is.GreaterThan(p.Bottom.Y - 1e-3f), what);
                        Assert.That(Math.Min(Math.Min(p.BottomHalf.X, p.BottomHalf.Y), Math.Min(p.TopHalf.X, p.TopHalf.Y)), Is.GreaterThan(0f), what);
                    }

                    // The same on both sides of the road.
                    Assert.That(shape.Parts.Sum(p => p.Bottom.X), Is.EqualTo(0f).Within(1e-3f), what);
                    var feet = new List<PierFoot>();
                    BridgePiers.Feet(form, brief, feet);
                    Assert.That(feet, Is.Not.Empty, what);
                }
            }
        }

        [Test]
        public void APortalLeavesTheStreetFree()
        {
            var feet = new List<PierFoot>();
            BridgePiers.Feet(BridgePierForm.Portal, new PierBrief(5f, 8f, 0.8f, clear: 9f), feet);
            Assert.That(feet.Count, Is.EqualTo(2));
            foreach (PierFoot f in feet) Assert.That(Math.Abs(f.Across) - f.HalfAcross, Is.GreaterThanOrEqualTo(9f - 1e-3f));
        }

        [Test]
        public void AFoundationCoversTheFeetAndAPlainPiersStaysAsItWas()
        {
            var brief = new PierBrief(6f, 60f, 0.8f, clear: 9f);
            BridgeFoundationSize plain = BridgeFoundations.Size(BridgeSupport.Pier, 12f, 40f, new BridgeStand(60f, false), false, false);
            foreach (BridgePierForm form in Forms)
            {
                BridgeFoundationSize size = BridgePiers.Foundation(form, brief, plain);
                Assert.That(size.Depth, Is.EqualTo(plain.Depth));
                if (form == BridgePierForm.Wall || form == BridgePierForm.TwinColumn)
                {
                    Assert.That((size.Across, size.Along), Is.EqualTo((plain.Across, plain.Along)), form.ToString());
                    continue;
                }

                var feet = new List<PierFoot>();
                BridgePiers.Feet(form, brief, feet);
                foreach (PierFoot f in feet)
                {
                    Assert.That(size.Across * 0.5f, Is.GreaterThanOrEqualTo(Math.Abs(f.Across) + f.HalfAcross), form.ToString());
                    Assert.That(size.Along * 0.5f, Is.GreaterThanOrEqualTo(Math.Abs(f.Along) + f.HalfAlong), form.ToString());
                }
            }
        }

        [Test]
        public void TheDesignsPierIsTakenWhereNoneIsAskedFor()
        {
            var design = new BridgeFormSpec("test_design", BridgeType.Viaduct) { Pier = BridgePierForm.TimberBent };
            Assert.That(BridgePiers.Resolve(BridgePierForm.Portal, design, 5f), Is.EqualTo(BridgePierForm.Portal));
            Assert.That(BridgePiers.Resolve(BridgePierForm.Auto, design, 5f), Is.EqualTo(BridgePierForm.TimberBent));
            Assert.That(BridgePiers.Resolve(BridgePierForm.Auto, BridgeRules.Default().FormOf(BridgeType.Viaduct), 5f), Is.EqualTo(BridgePierForm.Wall));
            Assert.That(BridgePiers.Resolve(BridgePierForm.Auto, BridgeRules.Default().FormOf(BridgeType.Viaduct), 12f), Is.EqualTo(BridgePierForm.TwinColumn));
        }

        [Test]
        public void AnEdgeIsChosenByTheStripNextToIt()
        {
            CrossSection Of(params LaneType[] lanes) =>
                new CrossSection("test", "test", RoadClass.Local, 10f, lanes.Select(l => new LaneSpec(l, LaneDirection.Both, 3f, Surface.Asphalt)).ToArray());
            CrossSection road = Of(LaneType.Sidewalk, LaneType.Driving, LaneType.Buffer);
            Assert.That((BridgeEdges.Of(road, right: false), BridgeEdges.Of(road, right: true)), Is.EqualTo((BridgeEdge.Railing, BridgeEdge.Parapet)));
            Assert.That(BridgeEdges.Of(Of(LaneType.Shoulder, LaneType.Driving), right: false), Is.EqualTo(BridgeEdge.Parapet));
            Assert.That(BridgeEdges.Of(Of(LaneType.Buffer, LaneType.Rail, LaneType.Buffer), right: true), Is.EqualTo(BridgeEdge.Walkway));
            CrossSection maglev = RoadPresets.Get(RailPresets.DefaultId(RailKind.Maglev, 2, Electrification.None, RailRules.Current));
            Assert.That(BridgeEdges.Of(maglev, right: true), Is.EqualTo(BridgeEdge.None));
        }

        [Test]
        public void MasonryIsLaidInCoursesWithJoints()
        {
            const int stone = BridgePatterns.Stone.Size / BridgePatterns.Stone.Courses, brick = BridgePatterns.Brick.Size / BridgePatterns.Brick.Courses;
            Assert.That(BridgePatterns.Stone.Shade(20, stone / 2), Is.GreaterThan(BridgePatterns.Stone.Shade(20, 0) + 30), "a stone is lighter than the joint under it");
            Assert.That(BridgePatterns.Brick.Shade(12, brick / 2), Is.GreaterThan(BridgePatterns.Brick.Shade(12, 0) + 20));
            for (int y = 0; y < BridgePatterns.Timber.Size; y += 7)
            {
                Assert.That(BridgePatterns.Timber.Shade(5 + BridgePatterns.Timber.Size, y), Is.EqualTo(BridgePatterns.Timber.Shade(5, y)), "it repeats");
            }
        }
    }
}
