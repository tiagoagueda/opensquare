using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Bridges as the road meshes draw them (issue #1765): decks as deep as they are priced and checked, with piers up to
    /// them, one tower where two spans share it, arches that stand on something, a maglev's beams on their own piers, and
    /// an open movable span with nothing left in the air. No map is open, so the ground is flat at 0.
    /// </summary>
    public class BridgeMeshTests
    {
        const float Half = 6f;

        static BridgePath Straight(float height, float length)
        {
            var points = new float3[33];
            for (int k = 0; k < points.Length; k++) points[k] = new float3(0f, height, length * k / (points.Length - 1));
            return new BridgePath(points);
        }

        static RoadMeshBuilder Draw(float height, float length, params BridgeSpan[] spans) => Draw(RoadEngineering.DeckDepth, height, length, spans);

        static RoadMeshBuilder Draw(float slab, float height, float length, BridgeSpan[] spans)
        {
            var mesh = new RoadMeshBuilder { DeckEdgeDepth = slab };
            mesh.AddBridges(Straight(height, length), spans, Half);
            return mesh;
        }

        /// <summary>The triangles of concrete and steel with their middle between two points along the bridge.</summary>
        static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Solid(RoadMeshBuilder mesh, float from, float to)
        {
            foreach ((Vector3, Vector3, Vector3) t in Solid(mesh, from, to, RoadMeshBuilder.PavementSubMesh)) yield return t;
            foreach ((Vector3, Vector3, Vector3) t in Solid(mesh, from, to, RoadMeshBuilder.PaintedSteelSubMesh)) yield return t;
        }

        static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Solid(RoadMeshBuilder mesh, float from, float to, int subMesh)
        {
            IReadOnlyList<int> t = mesh.TrianglesOf(subMesh);
            IReadOnlyList<Vector3> v = mesh.Vertices;
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                float z = (a.z + b.z + c.z) / 3f;
                if (z >= from && z <= to) yield return (a, b, c);
            }
        }

        static float Lowest(IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> triangles)
        {
            float low = float.MaxValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in triangles) low = math.min(low, math.min(a.y, math.min(b.y, c.y)));
            return low;
        }

        [TestCase(BridgeType.CableStayed, 300f)]
        [TestCase(BridgeType.Suspension, 600f)]
        [TestCase(BridgeType.Bascule, 80f)]
        [TestCase(BridgeType.Swing, 100f)]
        [TestCase(BridgeType.VerticalLift, 120f)]
        public void ADeckIsDrawnAsDeepAsItIsCheckedAndItsSupportsReachIt(BridgeType type, float length)
        {
            const float height = 60f;
            float depth = BridgeRules.Current.DepthAt(type, length);
            RoadMeshBuilder mesh = Draw(height, length + 60f, new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 30f + length, type),
                new BridgeSpan(30f + length, length + 60f, BridgeType.Viaduct));

            // Off the middle, where a swing span has its pivot pier.
            float at = 30f + length * 0.25f;
            Assert.That(Lowest(Solid(mesh, at - 5f, at + 5f)), Is.EqualTo(height - depth).Within(0.01f));

            // At the support something level lies right under the deck.
            bool carried = false;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 26f, 34f))
            {
                foreach (Vector3 p in new[] { a, b, c }) carried |= math.abs(p.y - (height - depth)) < 0.01f && math.abs(p.z - 30f) > 0.1f && p.z < 34f;
            }

            Assert.That(carried, Is.True);
        }

        [TestCase(BridgeForm.ThroughTruss, 30f, RoadMeshBuilder.SlabDepth)]
        [TestCase(BridgeForm.ThroughTruss, 45f, RoadMeshBuilder.SlabDepth)]
        [TestCase(BridgeForm.ThroughTruss, 45f, RoadEngineering.DeckDepth)]
        [TestCase(BridgeForm.ThroughTruss, 100f, RoadMeshBuilder.SlabDepth)]
        [TestCase(BridgeForm.DeckTruss, 60f, RoadMeshBuilder.SlabDepth)]
        [TestCase(BridgeForm.DeckTruss, 60f, RoadEngineering.DeckDepth)]
        [TestCase(BridgeForm.DeckTruss, 150f, RoadMeshBuilder.SlabDepth)]
        public void ATrussReachesAsHighAndAsDeepAsItIsCheckedAndLeavesTheRoadFree(BridgeForm form, float length, float slab)
        {
            const float height = 40f;
            BridgeRules rules = BridgeRules.Current;
            var span = new BridgeSpan(0f, length, BridgeType.Girder, form: form);
            RoadMeshBuilder mesh = Draw(slab, height, length, new[] { span });
            float over = rules.SuperstructureAt(span, length * 0.5f), under = rules.DepthAt(BridgeType.Girder, length, form);
            float high = float.MinValue, low = float.MaxValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 2f, length - 2f, RoadMeshBuilder.PaintedSteelSubMesh))
            {
                high = math.max(high, math.max(a.y, math.max(b.y, c.y)));
                low = math.min(low, math.min(a.y, math.min(b.y, c.y)));
                foreach (Vector3 p in new[] { a, b, c, (a + b + c) / 3f })
                {
                    Assert.That(math.abs(p.x) < Half - 0.01f && p.y > height + 0.01f && p.y < height + 5.7f, Is.False, $"{p} stands in the road");
                }
            }

            Assert.That(low, Is.EqualTo(height - under).Within(0.05f));
            if (over > 0f) Assert.That(high, Is.EqualTo(height + over).Within(0.05f));
            else Assert.That(high, Is.LessThanOrEqualTo(height));
        }

        static BridgeFormSpec Spec(BridgeForm form)
        {
            foreach (BridgeFormSpec spec in BridgeRules.Current.Forms) if (spec.Form == form) return spec;
            return null;
        }

        static IEnumerable<Vector3> Points(RoadMeshBuilder mesh, float from, float to)
        {
            foreach (int subMesh in new[] { RoadMeshBuilder.PavementSubMesh, RoadMeshBuilder.PaintedSteelSubMesh, RoadMeshBuilder.WeatheringSteelSubMesh, RoadMeshBuilder.CableSubMesh })
            {
                foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, from, to, subMesh))
                {
                    yield return a;
                    yield return b;
                    yield return c;
                    yield return (a + b + c) / 3f;
                }
            }
        }

        [TestCase(BridgeForm.Extradosed, 134f, false)]
        [TestCase(BridgeForm.OnePylon, 200f, false)]
        [TestCase(BridgeForm.OnePylon, 200f, true)]
        [TestCase(BridgeForm.SeveralPylons, 200f, false)]
        [TestCase(BridgeForm.SelfAnchored, 219f, false)]
        [TestCase(BridgeForm.SuspensionFootbridge, 60f, false)]
        public void ACableBridgeReachesAsHighAndAsDeepAsItIsCheckedAndLeavesTheRoadFree(BridgeForm form, float length, bool above)
        {
            const float height = 60f, side = 60f;
            BridgeRules rules = BridgeRules.Current;
            BridgeType type = Spec(form).Family;
            RoadMeshBuilder mesh = Draw(height, length + 2f * side, new BridgeSpan(0f, side, BridgeType.Viaduct), new BridgeSpan(side, side + length, type, above, form),
                new BridgeSpan(side + length, length + 2f * side, BridgeType.Viaduct));
            float high = float.MinValue;
            foreach (Vector3 p in Points(mesh, 0f, length + 2f * side))
            {
                high = math.max(high, p.y);
                Assert.That(math.abs(p.x) < Half - 0.01f && p.y > height + 0.05f && p.y < height + 5.7f, Is.False, $"{p} stands in the road");
            }

            Assert.That(high, Is.EqualTo(height + rules.TowerHeight(type, length, form)).Within(0.6f));
            float at = side + length * 0.5f, low = height - rules.DepthAt(type, length, form);
            // A footbridge's deck is the path's own slab; its hangers end in it.
            if (form == BridgeForm.SuspensionFootbridge) foreach (Vector3 p in Points(mesh, at - 5f, at + 5f)) Assert.That(p.y, Is.GreaterThan(low));
            else Assert.That(Lowest(Solid(mesh, at - 5f, at + 5f)), Is.EqualTo(low).Within(0.05f));
        }

        [Test]
        public void ABridgeWithOnePylonHasNoneAtItsOtherEnd()
        {
            foreach (bool above in new[] { false, true })
            {
                RoadMeshBuilder mesh = Draw(40f, 300f, new BridgeSpan(0f, 50f, BridgeType.Viaduct), new BridgeSpan(50f, 250f, BridgeType.CableStayed, above, BridgeForm.OnePylon), new BridgeSpan(250f, 300f, BridgeType.Viaduct));
                float near = float.MinValue, far = float.MinValue;
                foreach (Vector3 p in Points(mesh, 40f, 60f)) near = math.max(near, p.y);
                foreach (Vector3 p in Points(mesh, 240f, 260f)) far = math.max(far, p.y);
                Assert.That(above ? far : near, Is.GreaterThan(70f));
                Assert.That(above ? near : far, Is.LessThan(56f));
            }
        }

        [Test]
        public void EverySpanThatOpensInItsOwnWayLeavesNothingBehindItOnTheRoadAndItsPiecesTogetherAreItsDeck()
        {
            const float height = 12f;
            CrossSection section = RoadPresets.Get(RoadPresets.LocalStreet);
            foreach (BridgeFormSpec spec in BridgeRules.Current.Forms)
            {
                if (!MovableMotion.Has(spec.Form)) continue;
                float length = spec.MainSpan, total = length + 60f;
                var span = new BridgeSpan(30f, 30f + length, spec.Family, form: spec.Form);
                BridgePath path = Straight(height, total);
                Bezier3 curve = Bezier3.Line(new float3(0f, height, 0f), new float3(0f, height, total));
                var frame = new MovableFrame(spec.Form, length, Half, spec.DepthAt(length));
                var pieces = new List<(float From, float To)>();
                MovableMotion.Pieces(frame, pieces);
                float low = float.MaxValue;
                for (int i = 0; i < pieces.Count; i++)
                {
                    (float from, float to) = pieces[i];
                    var piece = new RoadMeshBuilder();
                    piece.AddMovablePiece(path, curve.Sub((30f + from) / total, (30f + to) / total), section, span, i, from, to);
                    Assert.That(piece.Vertices.Count, Is.GreaterThan(0), $"{spec.Key}, piece {i}");
                    foreach (Vector3 v in piece.Vertices) Assert.That(float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z), Is.True, spec.Key);
                    foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(piece, 30f + from, 30f + to)) low = math.min(low, math.min(a.y, math.min(b.y, c.y)));
                }

                Assert.That(low, Is.LessThanOrEqualTo(height - spec.DepthAt(length) + 0.05f), spec.Key);

                // What stays when it is open: nothing over the road that a boat's mast or a lorry would meet.
                var open = new RoadMeshBuilder { DeckEdgeDepth = RoadEngineering.DeckDepth };
                open.OpenSpans.Add(1);
                open.AddBridges(path, new[] { new BridgeSpan(0f, 30f, BridgeType.Viaduct), span, new BridgeSpan(30f + length, total, BridgeType.Viaduct) }, Half);
                foreach (Vector3 p in Points(open, 0f, total)) Assert.That(math.abs(p.x) < Half - 0.01f && p.y > height + 0.05f && p.y < height + 5.7f, Is.False, $"{spec.Key}: {p} stands in the road");
                float middle = 30f + length * 0.5f, reach = length * 0.15f;
                foreach (Vector3 p in Points(open, middle - reach, middle + reach)) Assert.That(math.abs(p.x) < Half && p.y > height - spec.DepthAt(length) - 0.5f, Is.False, $"{spec.Key}: {p} stays over the water");
            }
        }

        [Test]
        public void AStressRibbonHangsBetweenItsEnds()
        {
            const float height = 20f, length = 85f;
            var spans = new[] { new BridgeSpan(0f, length, BridgeType.Girder, form: BridgeForm.StressRibbon) };
            BridgePath path = Straight(height, length);
            path = path.Hanging(path.HungBy(spans, BridgeRules.Current));
            Assert.That(path.PositionAt(length * 0.5f).y, Is.EqualTo(height - length / 50f).Within(0.02f));
            Assert.That(path.PositionAt(0f).y, Is.EqualTo(height).Within(1e-3f));
            Assert.That(path.PositionAt(length).y, Is.EqualTo(height).Within(1e-3f));
        }

        [Test]
        public void ADesignWithoutADrawingLooksAsItsFamilyDoes()
        {
            foreach (BridgeFormSpec form in BridgeRules.Current.Forms)
            {
                float length = math.min(form.MaxSpan, form.MainSpan);
                RoadMeshBuilder mesh = Draw(60f, length, new BridgeSpan(0f, length, form.Family, form.Place == BridgeArchPlace.Over, form.Form));
                Assert.That(mesh.Vertices.Count, Is.GreaterThan(0), form.Key);
                foreach (Vector3 v in mesh.Vertices) Assert.That(float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z), Is.True, form.Key);
            }
        }

        [Test]
        public void ASwingSpanTurnsOnAPierInItsMiddle()
        {
            RoadMeshBuilder mesh = Draw(12f, 100f, new BridgeSpan(0f, 100f, BridgeType.Swing));
            Assert.That(Lowest(Solid(mesh, 45f, 55f)), Is.EqualTo(-0.5f).Within(0.01f));
        }

        [Test]
        public void TwoSpansShareOneTower()
        {
            var one = new BridgeSpan(100f, 400f, BridgeType.CableStayed);
            RoadMeshBuilder single = Draw(40f, 800f, one);
            RoadMeshBuilder pair = Draw(40f, 800f, one, new BridgeSpan(400f, 700f, BridgeType.CableStayed));
            int Standing(RoadMeshBuilder mesh, float at)
            {
                int n = 0;
                foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, at - 4f, at + 4f)) n += math.max(a.y, math.max(b.y, c.y)) > 100f ? 1 : 0;
                return n;
            }

            Assert.That(Standing(single, 400f), Is.GreaterThan(0));
            Assert.That(Standing(pair, 400f), Is.EqualTo(Standing(single, 400f)));
        }

        [Test]
        public void ADeckArchStandsOnTheGroundHoweverDeepTheValley()
        {
            const float height = 90f, length = 150f;
            RoadMeshBuilder mesh = Draw(height, length + 60f, new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 30f + length, BridgeType.Arch),
                new BridgeSpan(30f + length, length + 60f, BridgeType.Viaduct));
            float springing = height - BridgeRules.Current.DepthAt(BridgeType.Arch, length) - BridgeRules.Current.ArchRise(length);

            // A block as wide as the ribs, under both, from the ground to where they spring.
            float reach = 0f, top = float.MinValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 26f, 34f))
            {
                foreach (Vector3 p in new[] { a, b, c })
                {
                    if (p.y < 0f) reach = math.max(reach, math.abs(p.x));
                    if (p.y < springing + 3f) top = math.max(top, p.y);
                }
            }

            Assert.That(reach, Is.GreaterThan(Half * 0.6f));
            Assert.That(top, Is.GreaterThanOrEqualTo(springing - 1f));
        }

        [Test]
        public void ASuspensionBridgeIsHeldAtItsEnds()
        {
            RoadMeshBuilder mesh = Draw(30f, 1000f, new BridgeSpan(0f, 150f, BridgeType.Viaduct), new BridgeSpan(150f, 750f, BridgeType.Suspension),
                new BridgeSpan(750f, 1000f, BridgeType.Viaduct));
            // The cable comes down where an anchorage stands on the ground, wider than the deck.
            float wide = 0f;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, -5f, 5f)) wide = math.max(wide, math.max(math.abs(a.x), math.max(math.abs(b.x), math.abs(c.x))));
            Assert.That(wide, Is.GreaterThan(Half + 1f));
        }

        [Test]
        public void AViaductsDeckLiesOnBeamsAndAShortSpansIsOneSlab()
        {
            RoadMeshBuilder Viaduct(float span)
            {
                var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadMeshBuilder.SlabDepth };
                mesh.AddBridges(Straight(20f, span * 2f), new[] { new BridgeSpan(0f, span, BridgeType.Viaduct), new BridgeSpan(span, span * 2f, BridgeType.Viaduct) }, Half);
                return mesh;
            }

            float depth = BridgeRules.Current.DepthAt(BridgeType.Viaduct, 30f);
            RoadMeshBuilder beams = Viaduct(30f), slab = Viaduct(14f);
            Assert.That(Lowest(Solid(beams, 5f, 25f)), Is.EqualTo(20f - depth).Within(0.01f));
            Assert.That(Lowest(Solid(slab, 3f, 11f)), Is.EqualTo(20f - depth).Within(0.01f));
            Assert.That(beams.HasLevelsOfDetail, Is.True, "far off, one block");
            Assert.That(slab.HasLevelsOfDetail, Is.False);
        }

        [Test]
        public void ADecksEdgesHaveParapetsButNotAcrossAnOpenSpanNorWhereAnotherDeckIs()
        {
            CrossSection section = RoadPresets.Get(RoadPresets.LocalStreet);
            var spans = new[] { new BridgeSpan(0f, 40f, BridgeType.Viaduct), new BridgeSpan(40f, 80f, BridgeType.Bascule), new BridgeSpan(80f, 120f, BridgeType.Viaduct) };
            RoadMeshBuilder Edges(bool open, bool left, float to = 120f)
            {
                var mesh = new RoadMeshBuilder();
                if (open) mesh.OpenSpans.Add(1);
                mesh.AddDeckEdges(Straight(10f, 120f), spans, section, 0f, to, left);
                return mesh;
            }

            Assert.That(Solid(Edges(false, true), 45f, 75f), Is.Not.Empty);
            Assert.That(Solid(Edges(true, true), 41f, 79f), Is.Empty);
            Assert.That(Solid(Edges(false, true, to: 100f), 100.1f, 120f), Is.Empty, "not into the junction");
            foreach ((Vector3 a, Vector3 _, Vector3 _) in Solid(Edges(false, false), 0f, 120f)) Assert.That(a.x, Is.GreaterThan(0f));
        }

        [Test]
        public void EveryMaterialHasASubmeshOfItsOwn()
        {
            var seen = new HashSet<int>();
            foreach (BridgeMaterial material in (BridgeMaterial[])System.Enum.GetValues(typeof(BridgeMaterial))) Assert.That(seen.Add(RoadMeshBuilder.SubMeshOf(material)), Is.True, material.ToString());
            Assert.That(seen.Contains(RoadMeshBuilder.CableSubMesh), Is.False);
        }

        static CrossSection Track(RailKind kind) => RoadPresets.Get(RailPresets.DefaultId(kind, 2, kind == RailKind.Maglev ? Electrification.None : Electrification.Overhead, RailRules.Current));

        [Test]
        public void AMaglevOnPlannedSpansStandsOnItsOwnPiersAndOnASlabWhereAnotherBridgeCarriesIt()
        {
            const float height = 20f, length = 200f;
            CrossSection section = Track(RailKind.Maglev);
            Assume.That(section, Is.Not.Null);
            var spans = new[]
            {
                new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 60f, BridgeType.Viaduct),
                new BridgeSpan(60f, 140f, BridgeType.Girder), new BridgeSpan(140f, 200f, BridgeType.Viaduct),
            };
            var mesh = new RoadMeshBuilder();
            mesh.AddMaglevBridges(Straight(height, length), Bezier3.Line(new float3(0f, height, 0f), new float3(0f, height, length)), length, 0f, 1f, spans, section);

            float underside = height + RoadMeshBuilder.AsphaltY + MaglevGuideway.UndersideHeight;
            Assert.That(Lowest(Solid(mesh, 5f, 25f, RoadMeshBuilder.ConcreteSubMesh)), Is.EqualTo(underside).Within(0.01f), "the deep beam in the air");
            float top = float.MinValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 29f, 31f)) top = math.max(top, math.max(a.y, math.max(b.y, c.y)));
            Assert.That(top, Is.EqualTo(underside).Within(0.01f), "a pier up to it where two spans meet");
            float slab = float.MinValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 90f, 110f)) slab = math.max(slab, math.max(a.y, math.max(b.y, c.y)));
            Assert.That(slab, Is.EqualTo(height + RoadMeshBuilder.AsphaltY).Within(0.01f), "a slab under the beams on the girder");
        }

        [Test]
        public void NothingOfTheTrackStaysAcrossAnOpenSpanAndItsLeafCarriesIt()
        {
            const float height = 12f, length = 120f;
            CrossSection section = Track(RailKind.Commuter);
            Assume.That(section, Is.Not.Null);
            Bezier3 curve = Bezier3.Line(new float3(0f, height, 0f), new float3(0f, height, length));
            var mesh = new RoadMeshBuilder();
            mesh.DeckGaps.Add(new float2(1f / 3f, 2f / 3f));
            mesh.AddSegment(curve, length, section, deck: true, piers: false);
            for (int subMesh = 0; subMesh < 10; subMesh++) Assert.That(Solid(mesh, 43f, 77f, subMesh), Is.Empty, $"submesh {subMesh}");

            var leaf = new RoadMeshBuilder();
            leaf.AddMovableLeaf(Straight(height, length), curve.Sub(1f / 3f, 0.5f), section, new BridgeSpan(40f, 80f, BridgeType.Bascule), 40f, 60f);
            Assert.That(Solid(leaf, 41f, 59f, RoadMeshBuilder.RailSubMesh), Is.Not.Empty);
            Assert.That(Solid(leaf, 0f, 39.9f), Is.Empty);
            Assert.That(Solid(leaf, 60.1f, length), Is.Empty);
        }
    }
}
