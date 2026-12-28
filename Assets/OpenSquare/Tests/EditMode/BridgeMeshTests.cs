using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Shipping;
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

        [TestCase(BridgeType.Viaduct, BridgeForm.Standard, 40f, true)]
        [TestCase(BridgeType.Girder, BridgeForm.Standard, 80f, true)]
        [TestCase(BridgeType.Girder, BridgeForm.DeckTruss, 60f, true)]
        [TestCase(BridgeType.Girder, BridgeForm.ThroughTruss, 60f, true)]
        [TestCase(BridgeType.Arch, BridgeForm.Standard, 100f, true)]
        [TestCase(BridgeType.CableStayed, BridgeForm.Standard, 300f, true)]
        [TestCase(BridgeType.Suspension, BridgeForm.Standard, 600f, true)]
        [TestCase(BridgeType.Bascule, BridgeForm.Standard, 60f, false)]
        public void TheLinesOfABridgeHangOverItsUndersideAndNoneAtASpanThatOpens(BridgeType type, BridgeForm form, float length, bool hang)
        {
            const float height = 60f;
            CrossSection street = Core.Underground.BoreLines.With(RoadPresets.Get(RoadPresets.Default), Core.Underground.BoreLine.Water, true);
            var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadMeshBuilder.SlabDepth };
            mesh.AddBridgeLines(Straight(height, length + 60f), new[] { new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 30f + length, type, false, form),
                new BridgeSpan(30f + length, length + 60f, BridgeType.Viaduct) }, street);
            var under = new List<(Vector3 A, Vector3 B, Vector3 C)>(Solid(mesh, 31f, 29f + length, RoadMeshBuilder.BlueLaneSubMesh));
            Assert.That(under.Count > 0, Is.EqualTo(hang));
            if (hang) Assert.That(Lowest(under), Is.GreaterThanOrEqualTo(height - BridgeRules.Current.DepthAt(type, type == BridgeType.Viaduct ? 0f : length, form) - 1e-3f), "in the clear height below");
            else Assert.That(Lowest(Solid(mesh, 20f, 30f, RoadMeshBuilder.BlueLaneSubMesh)), Is.LessThan(0f), "down the pier and under the channel");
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

        [TestCase("concrete_slab", 12f)]
        [TestCase("concrete_slab", 18f)]
        [TestCase("rigid_frame", 20f)]
        [TestCase("integral_beam", 40f)]
        [TestCase("plate_girder", 55f)]
        [TestCase("plate_girder", 120f)]
        [TestCase("half_through_girder", 20f)]
        [TestCase("half_through_girder", 48f)]
        [TestCase("box_girder", 53f)]
        [TestCase("cantilever_box", 137f)]
        [TestCase("segmental_box", 31f)]
        [TestCase("timber_beam", 24f)]
        [TestCase("timber_trestle", 6f)]
        [TestCase("steel_trestle", 24f)]
        [TestCase("pony_truss", 22f)]
        [TestCase("glulam_truss", 49f)]
        [TestCase("double_deck_truss", 137f)]
        [TestCase("cantilever_truss", 120f)]
        [TestCase("panel_bridge", 20f)]
        [TestCase("panel_bridge", 55f)]
        [TestCase("covered_bridge", 43f)]
        public void ABeamDesignIsDrawnAsDeepAndAsHighAsItIsCheckedAndLeavesTheRoadFree(string key, float length)
        {
            const float height = 40f;
            BridgeRules rules = BridgeRules.Current;
            BridgeFormSpec form = rules.FormByKey(key);
            foreach (float slab in new[] { RoadMeshBuilder.SlabDepth, RoadEngineering.DeckDepth })
            {
                var spans = new[] { new BridgeSpan(0f, length, form.Family, form: form.Form) };
                RoadMeshBuilder mesh = Draw(slab, height, length, spans);
                float deep = math.max(slab, math.max(form.DepthAt(length), form.DepthOverPier(length))), high = float.MinValue, low = float.MaxValue, over = 0f;
                for (float x = 0f; x <= length; x += length / 32f) over = math.max(over, rules.SuperstructureAt(spans, 0, x));
                float ends = form.Pier == BridgePierForm.SteelTower ? length * 0.35f : math.min(2f, length * 0.2f); // what stands on the ground is there
                for (int subMesh = 0; subMesh <= RoadMeshBuilder.CableSubMesh; subMesh++)
                {
                    foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, ends, length - ends, subMesh))
                    {
                        high = math.max(high, math.max(a.y, math.max(b.y, c.y)));
                        low = math.min(low, math.min(a.y, math.min(b.y, c.y)));
                        foreach (Vector3 p in new[] { a, b, c, (a + b + c) / 3f })
                        {
                            Assert.That(math.abs(p.x) < Half - 0.01f && p.y > height + 0.01f && p.y < height + 5.7f, Is.False, $"{p} stands in the road");
                        }
                    }
                }

                if (low < float.MaxValue) Assert.That(low, Is.GreaterThanOrEqualTo(height - deep - 0.05f));
                if (over > 0f) Assert.That(high, Is.EqualTo(height + over).Within(0.06f));
                else if (low < float.MaxValue) Assert.That(high, Is.LessThanOrEqualTo(height + (form.Material == BridgeMaterial.Timber ? 0.4f : 0.01f)));
                if (slab > 1f || deep <= slab + 0.1f) continue;
                Assert.That(low, Is.LessThan(height - slab - 0.1f), "something holds the slab");
                if (key != "panel_bridge" && form.PierDepthRatio <= 0f) Assert.That(low, Is.EqualTo(height - deep).Within(0.12f));
            }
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
        public void ACantileverTrussesTowersStandWhereItsArmsMeet()
        {
            const float height = 40f;
            var spans = new[]
            {
                new BridgeSpan(0f, 100f, BridgeType.Girder, form: BridgeForm.CantileverTruss), new BridgeSpan(100f, 400f, BridgeType.Girder, form: BridgeForm.CantileverTruss),
                new BridgeSpan(400f, 500f, BridgeType.Girder, form: BridgeForm.CantileverTruss),
            };
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, 500f, spans);
            float Top(float from, float to)
            {
                float top = float.MinValue;
                foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, from, to, RoadMeshBuilder.PaintedSteelSubMesh)) top = math.max(top, math.max(a.y, math.max(b.y, c.y)));
                return top - height;
            }

            float tower = 300f / 5.1f;
            Assert.That(Top(95f, 105f), Is.EqualTo(tower).Within(0.7f));
            Assert.That(Top(395f, 405f), Is.EqualTo(tower).Within(0.7f));
            Assert.That(Top(230f, 270f), Is.LessThan(12f));
            Assert.That(Top(0f, 3f), Is.LessThan(8f));
        }

        [Test]
        public void TheLowerRoadOfADoubleDeckGoesOnUnderTheBridgeBeyond()
        {
            const float height = 40f;
            BridgeSpan truss = new BridgeSpan(30f, 167f, BridgeType.Girder, form: BridgeForm.DoubleDeckTruss);
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, 197f, new[] { new BridgeSpan(0f, 30f, BridgeType.Viaduct), truss, new BridgeSpan(167f, 197f, BridgeType.Viaduct) });
            float road = height - SharedStructures.LowerRoad(new[] { truss }, BridgeRules.Current, 5.5f, RoadEngineering.DeckDepth);
            Assert.That(road, Is.LessThan(height - 5.5f));
            for (int subMesh = 0; subMesh <= RoadMeshBuilder.CableSubMesh; subMesh++)
            {
                foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 20f, 40f, subMesh))
                {
                    bool beside = math.min(math.abs(a.x), math.min(math.abs(b.x), math.abs(c.x))) >= Half - 0.01f;
                    bool over = math.min(a.y, math.min(b.y, c.y)) > road + 5.4f, under = math.max(a.y, math.max(b.y, c.y)) < road + 0.05f;
                    Assert.That(beside || over || under, Is.True, $"{a} {b} {c}");
                }
            }
        }

        [Test]
        public void ATrestlesTowerIsBracedUnderItsShortSpanOnly()
        {
            const float height = 40f;
            BridgeSpan Span(float from, float to) => new BridgeSpan(from, to, BridgeType.Girder, form: BridgeForm.SteelTrestle);
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, 61f, new[] { Span(0f, 24.4f), Span(24.4f, 36.6f), Span(36.6f, 61f) });
            Assert.That(Lowest(Solid(mesh, 28f, 33f)), Is.LessThan(5f));
            Assert.That(Lowest(Solid(mesh, 5f, 19f)), Is.GreaterThan(height - 3f));
        }

        [Test]
        public void TheStrutsOfATrussAreWhereItsWiresHang()
        {
            BridgeRules rules = BridgeRules.Current;
            foreach ((BridgeForm form, float length) in new[] { (BridgeForm.ThroughTruss, 45f), (BridgeForm.ThroughTruss, 100f), (BridgeForm.GlulamTruss, 49f), (BridgeForm.CoveredBridge, 43f), (BridgeForm.CantileverTruss, 400f) })
            {
                var spans = new[] { new BridgeSpan(0f, length, BridgeType.Girder, form: form) };
                float[] under = RoadMeshBuilder.StrutsOver(rules, spans, 0, 0f);
                Assert.That(under, Is.Not.Null, form.ToString());
                foreach (float u in under) Assert.That(u, Is.InRange(5.7f, rules.FormOf(BridgeType.Girder, form).HeightAt(length)), form.ToString());
            }

            Assert.That(RoadMeshBuilder.StrutsOver(rules, new[] { new BridgeSpan(0f, 22f, BridgeType.Girder, form: BridgeForm.PonyTruss) }, 0, 0f), Is.Null, "open above");
            Assert.That(RoadMeshBuilder.StrutsOver(rules, new[] { new BridgeSpan(0f, 137f, BridgeType.Girder, form: BridgeForm.DoubleDeckTruss) }, 0, 10.9f)[3], Is.EqualTo(9.5f).Within(1e-3f));
        }

        /// <summary>Every triangle of a bridge but its cables, wherever its material puts it.</summary>
        static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Built(RoadMeshBuilder mesh, float from, float to)
        {
            foreach (int subMesh in new[]
            {
                RoadMeshBuilder.PavementSubMesh, RoadMeshBuilder.ConcreteSubMesh, RoadMeshBuilder.PaintedSteelSubMesh, RoadMeshBuilder.WeatheringSteelSubMesh,
                RoadMeshBuilder.StoneSubMesh, RoadMeshBuilder.BrickSubMesh, RoadMeshBuilder.TimberSubMesh,
            })
            {
                foreach ((Vector3, Vector3, Vector3) t in Solid(mesh, from, to, subMesh)) yield return t;
            }
        }

        [TestCase(BridgeForm.Standard, 60f, 40f)]
        [TestCase(BridgeForm.Standard, 400f, 120f)]
        [TestCase(BridgeForm.StoneArch, 16f, 30f)]
        [TestCase(BridgeForm.StoneArch, 40f, 30f)]
        [TestCase(BridgeForm.BrickArch, 18.1f, 30f)]
        [TestCase(BridgeForm.ConcreteDeckArch, 40f, 60f)]
        [TestCase(BridgeForm.ConcreteDeckArch, 150f, 60f)]
        [TestCase(BridgeForm.SteelDeckArch, 120f, 60f)]
        [TestCase(BridgeForm.SteelDeckArch, 500f, 140f)]
        [TestCase(BridgeForm.GlulamArch, 30f, 30f)]
        [TestCase(BridgeForm.GlulamArch, 61f, 30f)]
        [TestCase(BridgeForm.HalfThroughArch, 60f, 60f)]
        [TestCase(BridgeForm.HalfThroughArch, 300f, 60f)]
        [TestCase(BridgeForm.HalfThroughArch, 300f, 10f)]
        [TestCase(BridgeForm.TiedArch, 45f, 20f)]
        [TestCase(BridgeForm.TiedArch, 250f, 20f)]
        [TestCase(BridgeForm.NetworkArch, 45f, 20f)]
        [TestCase(BridgeForm.NetworkArch, 170f, 20f)]
        public void AnArchKeepsToTheLineItIsCheckedAtAndLeavesTheRoadFree(BridgeForm form, float length, float height)
        {
            BridgeRules rules = BridgeRules.Current;
            bool above = rules.FormOf(BridgeType.Arch, form).Place == BridgeArchPlace.Over;
            var span = new BridgeSpan(0f, length, BridgeType.Arch, above, form);
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, length, new[] { span });
            float ends = BridgeArchShape.IsVault(form) ? length * 0.15f : math.max(9f, length * 0.06f), crown = float.MinValue, under = float.MaxValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Built(mesh, 0f, length))
            {
                foreach (Vector3 p in new[] { a, b, c, (a + b + c) / 3f })
                {
                    Assert.That(math.abs(p.x) < Half - 0.01f && p.y > height + 0.01f && p.y < height + 5.7f, Is.False, $"{p} stands in the road");
                    Assert.That(p.y, Is.LessThanOrEqualTo(height + math.max(1.2f, rules.SuperstructureAt(span, p.z) + 0.1f)), $"{p} over the height it is checked at");

                    // Nearer its ends stand its piers and the blocks it springs from.
                    if (p.z < ends || p.z > length - ends) continue;
                    float deepest = OverheadClearance.DepthUnder(BridgeType.Arch, length, p.z / length, above, rules, form);
                    Assert.That(p.y, Is.GreaterThanOrEqualTo(height - deepest - (BridgeArchShape.IsVault(form) ? 0.2f : 0.1f)), $"{p} under the depth it is checked at");
                    if (math.abs(p.z - length * 0.5f) > length * 0.02f) continue;
                    crown = math.max(crown, p.y);
                    under = math.min(under, p.y);
                }
            }

            if (above) Assert.That(crown, Is.EqualTo(height + rules.SuperstructureAt(span, length * 0.5f)).Within(0.1f));
            Assert.That(under, Is.EqualTo(height - OverheadClearance.DepthUnder(BridgeType.Arch, length, 0.5f, above, rules, form)).Within(0.15f));
        }

        [TestCase(BridgeForm.StoneArch, 16f)]
        [TestCase(BridgeForm.BrickArch, 18.1f)]
        public void VaultsStandOnPiersOfMasonryThatLeaveTheirOpeningsFree(BridgeForm form, float length)
        {
            const float height = 30f;
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, 3f * length, new[]
            {
                new BridgeSpan(0f, length, BridgeType.Arch, form: form), new BridgeSpan(length, 2f * length, BridgeType.Arch, form: form),
                new BridgeSpan(2f * length, 3f * length, BridgeType.Arch, form: form),
            });
            Assert.That(Solid(mesh, 0f, 3f * length), Is.Empty, "no concrete and no steel");
            float wide = 0f;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Built(mesh, 0f, 3f * length))
            {
                foreach (Vector3 p in new[] { a, b, c })
                {
                    float off = math.abs(p.z - length);
                    if (p.y < 1f && off < length * 0.5f)
                    {
                        Assert.That(off, Is.LessThanOrEqualTo(BridgeRules.Current.PierMargin), "clear of what a pier keeps from");
                        wide = math.max(wide, math.abs(p.x));
                    }
                }
            }

            Assert.That(wide, Is.GreaterThanOrEqualTo(Half), "as wide as the road");
        }

        [TestCase(10f)]
        [TestCase(80f)]
        public void AHalfThroughArchSpringsFromBlocksOnTheGround(float height)
        {
            const float length = 200f;
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, length, new[] { new BridgeSpan(0f, length, BridgeType.Arch, true, BridgeForm.HalfThroughArch) });
            float foot = float.MaxValue, top = float.MinValue, rib = float.MaxValue;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, -9f, 9f, RoadMeshBuilder.PavementSubMesh))
            {
                foreach (Vector3 p in new[] { a, b, c })
                {
                    if (math.abs(p.x) <= Half) continue; // the pier and the slab
                    foot = math.min(foot, p.y);
                    top = math.max(top, p.y);
                }
            }

            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 0f, 9f, RoadMeshBuilder.PaintedSteelSubMesh)) rib = math.min(rib, math.min(a.y, math.min(b.y, c.y)));
            Assert.That(foot, Is.EqualTo(-0.5f).Within(0.01f));
            Assert.That(top, Is.GreaterThan(rib), "its rib stands in the block");
            Assert.That(rib, Is.GreaterThanOrEqualTo(0f), "and not in the ground");
        }

        [TestCase(BridgeForm.CanalBridgeConcrete, 36f)]
        [TestCase(BridgeForm.CanalBridgeSteel, 45f)]
        [TestCase(BridgeForm.CanalBridgeSteel, 106f)]
        public void ACanalBridgeHoldsItsWaterBetweenItsWallsAndIsAsDeepAsItIsChecked(BridgeForm form, float length)
        {
            const float height = 15f;
            RoadMeshBuilder mesh = Draw(RoadMeshBuilder.SlabDepth, height, length, new[] { new BridgeSpan(0f, length, BridgeType.Girder, form: form) });
            int water = 0;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(mesh, 0f, length, RoadMeshBuilder.WaterSubMesh))
            {
                foreach (Vector3 p in new[] { a, b, c }) Assert.That((p.y, math.abs(p.x) < Half - 0.8f), Is.EqualTo((height, true)));
                water++;
            }

            Assert.That(water, Is.GreaterThan(0));
            Assert.That(Lowest(Built(mesh, 5f, length - 5f)), Is.EqualTo(height - BridgeRules.Current.DepthAt(BridgeType.Girder, length, form)).Within(0.05f));
        }

        [Test]
        public void ACanalBridgeIsDrawnForItsOwnBoatsAndWithoutWaterWhenItIsEmpty()
        {
            const float height = 25f, length = 36f;
            const int boat = 5;
            TroughSection section = CanalBridges.Section(boat, true, true, BridgeForm.CanalBridgeConcrete);
            BridgeRules rules = CanalBridges.Rules(boat);
            RoadMeshBuilder Bridge(bool empty)
            {
                var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadMeshBuilder.SlabDepth, BridgeRulesUsed = rules, Trough = section, TroughEmpty = empty };
                mesh.AddBridges(Straight(height, length), new[] { new BridgeSpan(0f, length, BridgeType.Girder, form: BridgeForm.CanalBridgeConcrete) }, section.HalfWidth);
                return mesh;
            }

            float widest = 0f;
            foreach ((Vector3 a, Vector3 b, Vector3 c) in Solid(Bridge(false), 0f, length, RoadMeshBuilder.WaterSubMesh)) widest = math.max(widest, math.max(math.abs(a.x), math.max(math.abs(b.x), math.abs(c.x))));
            Assert.That(widest, Is.EqualTo(section.HalfWater).Within(0.01f), "as wide as its boats need");
            Assert.That(Lowest(Built(Bridge(false), 5f, length - 5f)), Is.EqualTo(height - rules.DepthAt(BridgeType.Girder, length, BridgeForm.CanalBridgeConcrete)).Within(0.05f));
            Assert.That(Solid(Bridge(true), 0f, length, RoadMeshBuilder.WaterSubMesh), Is.Empty);
        }

        [Test]
        public void AVaultsRoadRunsBetweenWallsOfItsOwnStone()
        {
            CrossSection section = RoadPresets.Get(RoadPresets.LocalStreet);
            RoadMeshBuilder Edges(BridgeForm form)
            {
                var mesh = new RoadMeshBuilder();
                mesh.AddDeckEdges(Straight(10f, 32f), new[] { new BridgeSpan(0f, 32f, BridgeType.Arch, form: form) }, section, 0f, 32f);
                return mesh;
            }

            Assert.That(Solid(Edges(BridgeForm.BrickArch), 0f, 32f, RoadMeshBuilder.BrickSubMesh), Is.Not.Empty);
            Assert.That(Solid(Edges(BridgeForm.StoneArch), 0f, 32f, RoadMeshBuilder.StoneSubMesh), Is.Not.Empty);
            Assert.That(Solid(Edges(BridgeForm.StoneArch), 0f, 32f), Is.Empty, "no railing beside it");
            Assert.That(Solid(Edges(BridgeForm.ConcreteDeckArch), 0f, 32f, RoadMeshBuilder.StoneSubMesh), Is.Empty);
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
        public void WhatIsNotThereOfAStressRibbonIsLeftOutOfThePieceItIsOnOnly()
        {
            // A road at 20 m whose middle third hangs and is not laid yet; its approaches are drawn whole.
            const float height = 20f, length = 180f;
            CrossSection section = RoadPresets.Get(RoadPresets.LocalStreet);
            Bezier3 curve = Bezier3.Line(new float3(0f, height, 0f), new float3(0f, height, length));
            var hung = new HungDeck();
            hung.Spans.Add((1f / 3f, 2f / 3f, 1.2f));
            Assert.That(hung.Stops(0f, 1f), Is.EqualTo(new[] { 0f, 1f / 3f, 2f / 3f, 1f }));
            RoadMeshBuilder Road(params float2[] gaps)
            {
                var mesh = new RoadMeshBuilder();
                mesh.DeckGaps.AddRange(gaps);
                mesh.AddHungSegment(curve, 0f, 1f, section, hung);
                Assert.That(mesh.DeckGaps, Is.EqualTo(gaps), "the caller's stay as they were");
                return mesh;
            }

            int Count(RoadMeshBuilder mesh, float from, float to)
            {
                int n = 0;
                for (int subMesh = 0; subMesh < 10; subMesh++) foreach ((Vector3, Vector3, Vector3) _ in Solid(mesh, from, to, subMesh)) n++;
                return n;
            }

            RoadMeshBuilder whole = Road(), open = Road(new float2(1f / 3f, 2f / 3f));
            Assert.That(Count(whole, 62f, 118f), Is.GreaterThan(0));
            Assert.That(Count(open, 62f, 118f), Is.Zero, "nothing over the span that is not laid");
            Assert.That(Count(open, 0f, 59f), Is.EqualTo(Count(whole, 0f, 59f)));
            Assert.That(Count(open, 121f, length), Is.EqualTo(Count(whole, 121f, length)));
        }

        [TestCase(BridgeForm.Extradosed, 134f)]
        [TestCase(BridgeForm.OnePylon, 200f)]
        [TestCase(BridgeForm.SeveralPylons, 200f)]
        [TestCase(BridgeForm.SuspensionFootbridge, 60f)]
        [TestCase(BridgeForm.SelfAnchored, 219f)]
        public void ATowerRisesWithTheWorks(BridgeForm form, float length)
        {
            const float height = 60f, side = 60f;
            var spans = new[]
            {
                new BridgeSpan(0f, side, BridgeType.Viaduct), new BridgeSpan(side, side + length, Spec(form).Family, form: form),
                new BridgeSpan(side + length, length + 2f * side, BridgeType.Viaduct),
            };
            float Top(BridgeStages stages)
            {
                var mesh = new RoadMeshBuilder { DeckEdgeDepth = RoadEngineering.DeckDepth, Stages = stages };
                mesh.AddBridges(Straight(height, length + 2f * side), spans, Half);
                float high = float.MinValue;
                foreach (Vector3 p in Points(mesh, 0f, length + 2f * side)) high = math.max(high, p.y);
                return high;
            }

            // The first half of the works raises the piers and towers, in tenths of their height over the ground at 0.
            float whole = height + BridgeRules.Current.TowerHeight(Spec(form).Family, length, form);
            Assert.That(Top(BridgeStages.Whole(3)), Is.EqualTo(whole).Within(0.6f));
            foreach (int tenths in new[] { 2, 5, 9 }) Assert.That(Top(BridgeStages.Building(3, tenths / 20.0)), Is.EqualTo(whole * tenths / 10f).Within(0.6f), $"{tenths} tenths");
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

            // Its piers are up, its spans are not (#1765): no slab hangs where the girder will be.
            var building = new RoadMeshBuilder { Stages = BridgeStages.Building(spans.Length, 0.5) };
            building.DeckGaps.Add(new float2(0f, 1f));
            building.AddMaglevBridges(Straight(height, length), Bezier3.Line(new float3(0f, height, 0f), new float3(0f, height, length)), length, 0f, 1f, spans, section);
            Assert.That(Solid(building, 90f, 110f), Is.Empty);
            Assert.That(Solid(building, 90f, 110f, RoadMeshBuilder.ConcreteSubMesh), Is.Empty);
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
