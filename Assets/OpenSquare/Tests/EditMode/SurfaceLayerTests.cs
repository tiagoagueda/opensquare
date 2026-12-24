using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Surfaces;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The surface layer (#701, #702): items, saves, anchoring to roads, and how they are laid on the ground.</summary>
    public sealed class SurfaceLayerTests
    {
        static readonly SurfaceFrame Flat = new SurfaceFrame();

        static float2[] Square(float x, float z, float side) =>
            new[] { new float2(x, z), new float2(x + side, z), new float2(x + side, z + side), new float2(x, z + side) };

        static SurfaceItem Area(float x, float z, float side, string material = SurfaceMaterials.Gravel, byte layer = 0) =>
            SurfaceAnchoring.Place(Flat, new SurfaceItem { Kind = SurfaceKind.Area, Material = material, Points = Square(x, z, side), Layer = layer });

        static SurfaceItem Stamp(string key, float x, float z) =>
            SurfaceAnchoring.Place(Flat, new SurfaceItem { Kind = SurfaceKind.Stamp, Material = key, Points = new[] { new float2(x, z) } });

        static SurfaceFrame Road(float length = 100f)
        {
            var frame = new SurfaceFrame();
            frame.AddSegment(7, Bezier3.Line(new float3(0f, 0f, 0f), new float3(0f, 0f, length)), 5f);
            return frame;
        }

        [Test]
        public void NumbersAreGivenOnceAndNeverAgain()
        {
            var layer = new SurfaceLayer();
            uint first = layer.Add(Area(0, 0, 10));
            Assert.That(first, Is.EqualTo(1));
            Assert.That(layer.Remove(first), Is.True);
            Assert.That(layer.Remove(first), Is.False);
            Assert.That(layer.Add(Area(0, 0, 10)), Is.EqualTo(2));
        }

        [Test]
        public void TheTopmostIsPicked()
        {
            var layer = new SurfaceLayer();
            uint under = layer.Add(Area(0, 0, 20));
            uint over = layer.Add(Area(5, 5, 5));
            Assert.That(layer.Pick(new float2(7, 7)).Id, Is.EqualTo(over));
            Assert.That(layer.Pick(new float2(1, 1)).Id, Is.EqualTo(under));
            Assert.That(layer.Pick(new float2(-0.2f, 3)).Id, Is.EqualTo(under), "a little slack at the rim");
            Assert.That(layer.Pick(new float2(-2, 3)), Is.Null);
            uint low = layer.Add(Area(0, 0, 20, SurfaceMaterials.Dirt));
            layer.Replace(low, Lowered(layer.Get(low)));
            Assert.That(layer.Pick(new float2(1, 1)).Id, Is.EqualTo(low));
        }

        static SurfaceItem Lowered(SurfaceItem item) => item.Copy();

        [Test]
        public void OverlappingItemsLieAtDifferentHeights()
        {
            var layer = new SurfaceLayer();
            SurfaceItem a = Area(0, 0, 20), b = Area(10, 0, 20), apart = Area(100, 0, 5), same = Area(0, 0, 20);
            foreach (SurfaceItem i in new[] { a, b, apart, same }) layer.Add(i);
            Assert.That(new[] { a.Level, b.Level, apart.Level, same.Level }, Is.EqualTo(new[] { 0, 1, 0, 2 }));

            // One put on a lower layer afterwards lifts the ones that lie on it.
            SurfaceItem high = Area(200, 0, 10, layer: 3), low = Area(200, 0, 10, layer: 1);
            layer.Add(high);
            layer.Add(low);
            Assert.That(low.Level, Is.EqualTo(0));
            Assert.That(high.Level, Is.EqualTo(1));
            Assert.That(layer.InChunk(SurfaceLayer.ChunkOf(high)).Last(), Is.SameAs(high));
        }

        [Test]
        public void StripsSideBySideAtAnAngleAreNotLiftedOverOneAnother()
        {
            var layer = new SurfaceLayer();
            var strips = Enumerable.Range(0, 20).Select(i => SurfaceAnchoring.Place(Flat, new SurfaceItem
            {
                Kind = SurfaceKind.Strip, Material = SurfaceMaterials.Concrete, Width = 0.5f, Points = new[] { new float2(i, 0), new float2(i + 10, 10) },
            })).ToList();
            foreach (SurfaceItem s in strips) layer.Add(s);
            Assert.That(strips.Select(s => s.Level).Distinct(), Is.EqualTo(new[] { 0 }));
            SurfaceItem across = SurfaceAnchoring.Place(Flat, new SurfaceItem
            {
                Kind = SurfaceKind.Strip, Material = SurfaceMaterials.Concrete, Width = 0.5f, Points = new[] { new float2(0, 5), new float2(30, 5) },
            });
            layer.Add(across);
            Assert.That(across.Level, Is.EqualTo(1));
        }

        [Test]
        public void WhatAHandAddsToAShapeIsNotACornerOfIt()
        {
            float2[] square = Square(0, 0, 10);
            Assert.That(SurfaceGeometry.Corners(square, 0.9f), Is.EqualTo(square));
            var clicked = new List<float2> { square[0], square[1], square[1], square[2], square[3], new float2(0.2f, 0.3f) };
            Assert.That(SurfaceGeometry.Corners(clicked, 0.9f), Is.EqualTo(square), "a double click, and the cursor back at the first corner");
            Assert.That(SurfaceGeometry.Corners(new[] { square[0], square[1], new float2(0.2f, 0.3f) }, 0.9f).Count, Is.EqualTo(3), "never fewer than a triangle");
        }

        [Test]
        public void TheRoadUnderAPlaceIsFoundAcrossACity()
        {
            var frame = new SurfaceFrame();
            for (ulong i = 0; i < 40; i++)
            {
                float x = i * 100f - 2000f;
                frame.AddSegment(i + 1, Bezier3.Line(new float3(x, 0f, -900f), new float3(x, 0f, 900f)), 5f);
                frame.AddNode(i + 101, new float3(x, 0f, 900f), 8f);
            }

            Assert.That(frame.RoadAt(new float2(-1996f, -899f)), Is.EqualTo(SurfaceAnchor.Segment(1)));
            Assert.That(frame.RoadAt(new float2(4f, 64f)), Is.EqualTo(SurfaceAnchor.Segment(21)));
            Assert.That(frame.RoadAt(new float2(6f, 64f)), Is.EqualTo(SurfaceAnchor.Ground));
            Assert.That(frame.RoadAt(new float2(3f, 896f)), Is.EqualTo(SurfaceAnchor.Node(121)), "the junction before its roads");
        }

        [Test]
        public void ManyStampsOverOneAnotherShareAHeight()
        {
            var layer = new SurfaceLayer();
            layer.Add(Area(0, 0, 20));
            var stamps = Enumerable.Range(0, 40).Select(i => Stamp(SurfaceStamps.Leaves, 10, 10)).ToList();
            foreach (SurfaceItem s in stamps) layer.Add(s);
            Assert.That(stamps.Select(s => s.Level).Distinct(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void EvenTheHighestLiesUnderTheRoads()
        {
            Assert.That(SurfaceMesher.GroundLift + SurfaceLayer.MaxLevel * SurfaceMesher.LevelLift + SurfaceMesher.StampLift, Is.LessThan(SurfaceFrame.RoadLift));
        }

        [Test]
        public void OnlyTheChunksThatChangedAreDrawnAgain()
        {
            var layer = new SurfaceLayer();
            layer.Add(Area(10, 10, 10));
            uint seen = layer.Version;
            uint far = layer.Add(Area(1000, 10, 10));
            var changed = new List<int2>();
            layer.ChangedSince(seen, changed);
            Assert.That(changed, Is.EqualTo(new[] { new int2(3, 0) }));
            seen = layer.Version;
            layer.Remove(far);
            layer.ChangedSince(seen, changed);
            Assert.That(changed, Is.EqualTo(new[] { new int2(3, 0) }), "an emptied chunk too");
            Assert.That(layer.InChunk(changed[0]), Is.Empty);
        }

        static byte[] Saved(SurfaceLayer layer)
        {
            using var s = new MemoryStream();
            layer.Write(new BinaryWriter(s));
            return s.ToArray();
        }

        static SurfaceLayer Loaded(byte[] bytes)
        {
            var layer = new SurfaceLayer();
            layer.Read(new BinaryReader(new MemoryStream(bytes)));
            return layer;
        }

        static SurfaceLayer Mixed()
        {
            SurfaceFrame road = Road();
            var layer = new SurfaceLayer();
            layer.Add(Area(300, 0, 20));
            layer.Remove(layer.Add(Area(0, 0, 5)));
            layer.Add(SurfaceAnchoring.Place(road, new SurfaceItem
            {
                Kind = SurfaceKind.Strip, Material = SurfaceMaterials.Calcada, Anchor = SurfaceAnchor.Segment(7), Width = 1.5f, Layer = 2, Yaw = 10f,
                Points = new[] { new float2(10, -2), new float2(40, 2) }, Text = "BUS", Params = new float4(1, 2, 3, 4), Flags = 9, BuiltMs = 5_000_000_000, CostCents = 1234,
            }));
            layer.Add(Stamp("stamp.of-a-mod", 50, 60));
            return layer;
        }

        [Test]
        public void ASaveBringsEverythingBack()
        {
            SurfaceLayer layer = Mixed();
            byte[] bytes = Saved(layer);
            SurfaceLayer back = Loaded(bytes);
            Assert.That(Saved(back), Is.EqualTo(bytes));
            Assert.That(back.Items.Select(i => i.Id), Is.EqualTo(new uint[] { 1, 3, 4 }));
            SurfaceItem strip = back.OnSegment(7).Single();
            Assert.That(strip.Text, Is.EqualTo("BUS"));
            Assert.That(strip.Params.w, Is.EqualTo(4f));
            Assert.That(strip.World[0].y, Is.EqualTo(10f).Within(0.1f));
            Assert.That(strip.WorldYaw, Is.EqualTo(layer.Get(3).WorldYaw));
            Assert.That(back.Add(Area(0, 0, 5)), Is.EqualTo(5), "numbers go on from where they were");
        }

        [Test]
        public void ADamagedSaveIsRefusedNotReadOn()
        {
            byte[] bytes = Saved(Mixed());
            for (int cut = 0; cut < bytes.Length; cut += 7)
            {
                Assert.That(() => Loaded(bytes.Take(cut).ToArray()), Throws.InstanceOf<IOException>().Or.InstanceOf<InvalidDataException>(), $"cut at {cut}");
            }

            byte[] nan = (byte[])bytes.Clone();
            byte[] x = BitConverter.GetBytes(300f);
            int at = Enumerable.Range(0, nan.Length - 4).First(i => nan.Skip(i).Take(4).SequenceEqual(x));
            BitConverter.GetBytes(float.NaN).CopyTo(nan, at);
            Assert.That(() => Loaded(nan), Throws.InstanceOf<InvalidDataException>());
        }

        [Test]
        public void PaintOnARoadStaysWhereItWasWhenTheRoadIsSplit()
        {
            var layer = new SurfaceLayer();
            SurfaceItem Mark(float along) => SurfaceAnchoring.Place(Road(), new SurfaceItem
            {
                Kind = SurfaceKind.Stamp, Material = SurfaceStamps.Manhole, Anchor = SurfaceAnchor.Segment(7), Points = new[] { new float2(along, 2f) }, Yaw = 30f,
            });
            uint near = layer.Add(Mark(20)), far = layer.Add(Mark(80));

            var split = new SurfaceFrame();
            split.AddSegment(8, Bezier3.Line(new float3(0, 0, 0), new float3(0, 0, 50)), 5f);
            split.AddSegment(9, Bezier3.Line(new float3(0, 0, 100), new float3(0, 0, 50)), 5f); // the other way round
            Assert.That(SurfaceAnchoring.Reanchor(layer, split), Is.EqualTo(2));
            Assert.That(layer.Get(near).Anchor, Is.EqualTo(SurfaceAnchor.Segment(8)));
            Assert.That(layer.Get(far).Anchor, Is.EqualTo(SurfaceAnchor.Segment(9)));
            Assert.That(math.distance(layer.Get(far).World[0], new float2(2, 80)), Is.LessThan(0.1f));
            Assert.That(math.cos(math.radians(layer.Get(far).WorldYaw - 30f)), Is.EqualTo(1f).Within(1e-3f), "still turned as it was");
            Assert.That(SurfaceAnchoring.Reanchor(layer, split), Is.EqualTo(0));
            Assert.That(SurfaceAnchoring.Reanchor(layer, new SurfaceFrame()), Is.EqualTo(2));
            Assert.That(layer.Anchored, Is.EqualTo(0), "with no road left they lie on the ground");
        }

        [Test]
        public void WhatIsPaintedIsHeldToTheRules()
        {
            SurfaceItem bow = Area(0, 0, 10);
            (bow.Points[1], bow.Points[2]) = (bow.Points[2], bow.Points[1]);
            Assert.That(SurfaceRules.Check(bow), Is.EqualTo(SurfaceProblem.CrossesItself));
            Assert.That(SurfaceRules.Check(Area(0, 0, 10)), Is.EqualTo(SurfaceProblem.None));
            Assert.That(SurfaceRules.Check(Area(0, 0, 0.5f)), Is.EqualTo(SurfaceProblem.TooSmall));
            Assert.That(SurfaceRules.Check(Area(0, 0, 300)), Is.EqualTo(SurfaceProblem.TooLarge));
            Assert.That(SurfaceRules.Check(Area(0, 0, 10, "surface.lava")), Is.EqualTo(SurfaceProblem.Unknown));
            SurfaceItem lawn = Area(0, 0, 10, SurfaceMaterials.Grass);
            lawn.Kind = SurfaceKind.Plaza;
            Assert.That(SurfaceRules.Check(lawn), Is.EqualTo(SurfaceProblem.Unknown), "a plaza is paved");
            lawn.Points[2] = new float2(float.NaN, 0);
            Assert.That(SurfaceRules.Check(lawn), Is.EqualTo(SurfaceProblem.Unknown));
            Assert.That(SurfaceRules.Check(Stamp("stamp.none", 0, 0)), Is.EqualTo(SurfaceProblem.Unknown));
        }

        [Test]
        public void EveryMaterialAndStampIsNamedDrawnAndPriced()
        {
            Assert.That(SurfaceMaterials.All.Count(m => m.Offered), Is.EqualTo(8));
            foreach (SurfaceMaterial m in SurfaceMaterials.All)
            {
                Assert.That(m.Name, Is.Not.Empty);
                Assert.That(SurfaceMaterials.CentsPerSquareMetre(m.Key), Is.GreaterThan(0), m.Key);
            }

            Assert.That(SurfaceStamps.All.Count, Is.GreaterThanOrEqualTo(8));
            foreach (SurfaceStamp stamp in SurfaceStamps.All)
            {
                byte[] pixels = SurfaceStamps.Pixels(stamp, 32);
                Assert.That(pixels, Is.EqualTo(SurfaceStamps.Pixels(stamp, 32)), "always the same picture");
                int seen = Enumerable.Range(0, 32 * 32).Count(i => pixels[i * 4 + 3] > 40);
                Assert.That(seen, Is.InRange(20, 1000), stamp.Key);
                Assert.That(pixels[3], Is.EqualTo(0), "the rim is see-through");
                Assert.That(SurfaceStamps.TryTile(stamp.Key, out _), Is.True);
            }

            byte[] atlas = SurfaceStamps.Atlas(out int side);
            Assert.That(atlas.Length, Is.EqualTo(side * side * 4));
        }

        [Test]
        public void PlazasAreALittleLeisureToThoseNear()
        {
            SurfaceItem big = Area(0, 0, 100, SurfaceMaterials.Calcada), small = Area(0, 0, 20, SurfaceMaterials.Setts);
            Assert.That(PlazaRules.LeisureAt(new[] { big }, new float2(50, 50)), Is.EqualTo(PlazaRules.LeisurePoints));
            Assert.That(PlazaRules.LeisureAt(new[] { big }, new float2(300, 50)), Is.InRange(5, 10));
            Assert.That(PlazaRules.LeisureAt(new[] { big }, new float2(600, 50)), Is.EqualTo(0));
            Assert.That(PlazaRules.LeisureAt(new[] { small }, new float2(10, 10)), Is.InRange(1, 5));
            Assert.That(PlazaRules.LeisureAt(new[] { small, big }, new float2(50, 50)), Is.EqualTo(PlazaRules.LeisurePoints), "the best one's, not the sum");
        }

        // ----- how they are laid -----

        static double MeshArea(SurfaceMesh mesh)
        {
            double sum = 0;
            for (int i = 0; i < mesh.Triangles.Count; i += 3)
            {
                float3 a = mesh.Positions[mesh.Triangles[i]], b = mesh.Positions[mesh.Triangles[i + 1]], c = mesh.Positions[mesh.Triangles[i + 2]];
                float3 up = math.cross(b - a, c - a);
                Assert.That(up.y, Is.GreaterThan(-1e-4f), "facing up");
                sum += up.y * 0.5;
            }

            return sum;
        }

        static float2[] Ell() => new[]
        {
            new float2(0, 0), new float2(60, 0), new float2(60, 20), new float2(20, 20), new float2(20, 60), new float2(0, 60),
        };

        [Test]
        public void AnAreaIsCoveredOnceAndFollowsTheGround()
        {
            float Hill(float x, float z) => 3f * math.sin(x * 0.08f) * math.cos(z * 0.05f);
            foreach (bool turned in new[] { false, true })
            {
                float2[] ring = turned ? Ell().Reverse().ToArray() : Ell();
                var frame = new SurfaceFrame(Hill);
                var mesher = new SurfaceMesher(frame, new float2(10, 10));
                mesher.Add(SurfaceAnchoring.Place(frame, new SurfaceItem { Kind = SurfaceKind.Area, Material = SurfaceMaterials.Setts, Points = ring }));
                SurfaceMesh mesh = mesher.Surfaces[SurfaceMaterials.Setts];
                Assert.That(MeshArea(mesh), Is.EqualTo(2000).Within(1));
                for (int i = 0; i < mesh.Triangles.Count; i += 3)
                {
                    float3 middle = (mesh.Positions[mesh.Triangles[i]] + mesh.Positions[mesh.Triangles[i + 1]] + mesh.Positions[mesh.Triangles[i + 2]]) / 3f;
                    float off = middle.y - Hill(middle.x + 10, middle.z + 10);
                    Assert.That(off, Is.InRange(0.02f, 0.09f));
                }
            }
        }

        [Test]
        public void FlatGroundNeedsFewPieces()
        {
            var mesher = new SurfaceMesher(Flat, default);
            mesher.Add(Area(0, 0, 32));
            Assert.That(mesher.Surfaces[SurfaceMaterials.Gravel].Triangles.Count / 3, Is.LessThanOrEqualTo(24));
        }

        [Test]
        public void AStripOnABendFollowsItsRoad()
        {
            var bend = new Bezier3(new float3(0, 0, 0), new float3(0, 0, 40), new float3(20, 0, 60), new float3(60, 0, 60));
            var frame = new SurfaceFrame();
            frame.AddSegment(3, bend, 6f);
            SurfaceItem strip = SurfaceAnchoring.Place(frame, new SurfaceItem
            {
                Kind = SurfaceKind.Strip, Material = SurfaceMaterials.Concrete, Width = 1f, Anchor = SurfaceAnchor.Segment(3),
                Points = new[] { new float2(5, 3), new float2(70, 3) },
            });
            List<float2> line = SurfaceKinds.Followed(strip, frame);
            foreach (float2 p in line) Assert.That(bend.DistanceXZ(new float3(p.x, 0, p.y)), Is.EqualTo(3f).Within(0.15f));
            var mesher = new SurfaceMesher(frame, default);
            mesher.Add(strip);
            Assert.That(MeshArea(mesher.Surfaces[SurfaceMaterials.Concrete]), Is.EqualTo(SurfaceGeometry.Length(line)).Within(1.5));
            Assert.That(mesher.Surfaces[SurfaceMaterials.Concrete].Positions[0].y, Is.EqualTo(SurfaceFrame.RoadLift + SurfaceMesher.RoadSurfaceLift).Within(1e-4f));
        }

        [Test]
        public void AStampLiesFlatAndTurned()
        {
            var mesher = new SurfaceMesher(Flat, default);
            SurfaceItem stamp = Stamp(SurfaceStamps.Tyres, 5, 5);
            stamp.Yaw = stamp.WorldYaw = 90f;
            mesher.Add(stamp);
            Assert.That(MeshArea(mesher.Stamps), Is.EqualTo(12).Within(0.01));
            Assert.That(mesher.Stamps.Positions.Max(p => p.x), Is.EqualTo(8f).Within(0.01f), "its length runs east");
            mesher.Add(Stamp("stamp.none", 0, 0));
            Assert.That(MeshArea(mesher.Stamps), Is.EqualTo(12).Within(0.01));
        }

        [Test]
        public void ThePathThroughAPlazaGoesRoundItsInnerCorner()
        {
            List<float2> path = SurfaceGeometry.PathInside(Ell(), new float2(60, 10), new float2(10, 60));
            Assert.That(path.Count, Is.EqualTo(3));
            Assert.That(path[1].x, Is.EqualTo(20f));
            Assert.That(path[1].y, Is.EqualTo(20f));
            Assert.That(SurfaceGeometry.PathInside(Ell(), new float2(1, 1), new float2(50, 10)).Count, Is.EqualTo(2));
            Assert.That(SurfaceGeometry.PathInside(Ell(), new float2(1, 1), new float2(50, 50)), Is.Null);
        }
    }
}
