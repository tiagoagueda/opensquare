using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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
        public void ASteelTowerIsOneBlockToWhatPassesAndOtherFeetStandAlone()
        {
            var brief = new PierBrief(6f, 40f, 0.8f, clear: 9f);
            var feet = new List<PierFoot>();
            var solids = new List<PierFoot>();
            foreach (BridgePierForm form in Forms)
            {
                BridgePiers.Feet(form, brief, feet);
                BridgePiers.Solids(form, brief, solids);
                bool braced = form == BridgePierForm.SteelTower || form == BridgePierForm.TimberBent;
                Assert.That(solids.Count, Is.EqualTo(braced ? 1 : feet.Count), form.ToString());
                foreach (PierFoot f in feet)
                {
                    Assert.That(solids.Any(s => Math.Abs(f.Across - s.Across) + f.HalfAcross <= s.HalfAcross + 1e-3f && Math.Abs(f.Along - s.Along) + f.HalfAlong <= s.HalfAlong + 1e-3f), Is.True, form.ToString());
                }
            }
        }

        [Test]
        public void APierBeingBuiltEndsAtTheHeightItHasReached()
        {
            var lean = new PierPart(new Vector3(4f, 0f, 0f), new Vector2(2f, 1f), new Vector3(0f, 10f, 0f), new Vector2(1f, 1f));
            PierPart half = lean.UpTo(5f);
            Assert.That(half.Bottom, Is.EqualTo(lean.Bottom));
            Assert.That(half.Top.Y, Is.EqualTo(5f).Within(1e-4f));
            Assert.That(half.Top.X, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(half.TopHalf.X, Is.EqualTo(1.5f).Within(1e-4f));
            Assert.That(lean.UpTo(12f).Top, Is.EqualTo(lean.Top));
        }

        [Test]
        public void APierIsTheLaterSpansAndReachesTheDeeperDeck()
        {
            BridgeRules rules = BridgeRules.Default();
            var spans = new[]
            {
                new BridgeSpan(0f, 30f, BridgeType.Viaduct, pier: BridgePierForm.Hammerhead), new BridgeSpan(30f, 130f, BridgeType.Girder, pier: BridgePierForm.V),
            };
            Assert.That(BridgePiers.SpansAt(spans, 30f, out BridgeSpan span, out BridgeSpan other), Is.True);
            Assert.That((span.Type, other.Type), Is.EqualTo((BridgeType.Girder, BridgeType.Viaduct)));
            Assert.That(BridgePiers.Between(span, other, 6f, 20f, rules, out PierBrief brief), Is.EqualTo(BridgePierForm.V));
            float deep = Math.Max(rules.DepthOverPier(BridgeType.Girder, 100f), rules.DepthOverPier(BridgeType.Viaduct, 30f));
            Assert.That(brief.Height, Is.EqualTo(20f - deep).Within(1e-3f));

            Assert.That(BridgePiers.SpansAt(spans, 130f, out span, out other), Is.True, "the end of the bridge");
            Assert.That((span.Type, other.Type), Is.EqualTo((BridgeType.Girder, BridgeType.Girder)));
            Assert.That(BridgePiers.SpansAt(spans, 60f, out _, out _), Is.False);
        }

        [Test]
        public void OnlyAnArchUnderTheDeckSpringsFromABlock()
        {
            BridgeRules rules = BridgeRules.Default();
            var plain = new BridgeSpan(0f, 30f, BridgeType.Viaduct);
            var arch = new BridgeSpan(30f, 130f, BridgeType.Arch);
            Assert.That(BridgePiers.ArchBlock(plain, plain, 6f, rules, out _, out _), Is.False);
            Assert.That(BridgePiers.ArchBlock(new BridgeSpan(30f, 130f, BridgeType.Arch, above: true), plain, 6f, rules, out _, out _), Is.False, "its ribs end at the deck");
            Assert.That(BridgePiers.ArchBlock(arch, plain, 6f, rules, out PierFoot foot, out float under), Is.True);
            Assert.That(under, Is.GreaterThan(rules.DepthAt(BridgeType.Arch, 100f)));
            Assert.That(under, Is.LessThan(rules.DepthAt(BridgeType.Arch, 100f) + rules.ArchRise(100f)), "over the springing of its ribs");
            Assert.That(foot.HalfAcross, Is.GreaterThan(0.6f * 6f));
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
