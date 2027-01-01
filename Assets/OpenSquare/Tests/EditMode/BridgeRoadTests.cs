using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Bridges on built roads: the spans an elevated road keeps, splits, saves,
    /// piers that block roads under them, the bridge type the player asks for,
    /// and road ends standing in the air.
    /// </summary>
    public class BridgeRoadTests
    {
        /// <summary>Ground at <c>baseHeight</c> with a bump of <c>bump</c> metres (negative: a valley) centred on the origin.</summary>
        sealed class Bump : IHeightSource
        {
            readonly float m_Base, m_Bump;

            public Bump(float baseHeight, float bump)
            {
                m_Base = baseHeight;
                m_Bump = bump;
            }

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = m_Base + m_Bump * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("Bridge Test World");

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            m_World.Dispose();
        }

        static void Open(float baseHeight, float bump) =>
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Bump(baseHeight, bump)), "Bump");

        static readonly Bezier3 AcrossTheMiddle = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));

        int Build(in Bezier3 curve, RoadVerticalMode mode, RoadShape shape = default) =>
            RoadNetworkEditor.BuildRoad(Em, curve, null, mode, TerraformContext.Game, out _, out _, shape: shape);

        List<(Entity entity, RoadSegment segment)> Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            var list = new List<(Entity, RoadSegment)>();
            foreach (Entity e in entities) list.Add((e, Em.GetComponentData<RoadSegment>(e)));
            return list;
        }

        List<RoadBridgeSpan> Spans(Entity segment)
        {
            var list = new List<RoadBridgeSpan>();
            if (!Em.HasBuffer<RoadBridgeSpan>(segment)) return list;
            foreach (RoadBridgeSpan s in Em.GetBuffer<RoadBridgeSpan>(segment)) list.Add(s);
            return list;
        }

        /// <summary>The segment whose curve passes nearest a point.</summary>
        (Entity entity, RoadSegment segment) At(float x, float z)
        {
            (Entity, RoadSegment) best = default;
            float least = float.MaxValue;
            foreach ((Entity e, RoadSegment s) in Segments())
            {
                float d = s.Curve.DistanceXZ(new float3(x, 0f, z));
                if (d < least) (least, best) = (d, (e, s));
            }

            return best;
        }

        static CrossSection Preset(string id) => RoadPresets.Get(id);

        [Test]
        public void ALowBridgeIsABridgeToWhatStandsOnItAndPassesUnderIt()
        {
            Open(50f, 0f);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -300), new float3(0, 0, 300)), Preset(RoadPresets.Footpath),
                RoadVerticalMode.FollowTerrain, TerraformContext.Game, out _, out _);

            // 4.5 m up: below the 6 m a viaduct starts at, but over a path, which needs 2.7 m and the deck.
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Auto, 4.5f, 4.5f)), Is.EqualTo(1));
            (Entity e, RoadSegment road) = At(200f, 0f);
            Assert.That(Spans(e).Count, Is.GreaterThan(0));
            Assert.That(KeptBridges.OnStructure(Em, e, road, road.Curve.ClosestT(float3.zero), 50f), Is.True, "over the path");
            Assert.That(KeptBridges.OnStructure(Em, e, road, 0.1f, 50f), Is.False, "on its bank");

            // A second path fits beside the first; a street does not, and would join neither the path's bridge nor pass it.
            var beside = Bezier3.Line(new float3(-60, 0, -300), new float3(60, 0, 300));
            Assert.That(RoadNetworkEditor.Plan(Em, beside, Preset(RoadPresets.LocalStreet), RoadVerticalMode.FollowTerrain, TerraformContext.Game).Issue,
                Is.EqualTo(RoadPlan.Problem.CrossingHeight));
        }

        [Test]
        public void ABridgeOverARailwayClearsItsWires()
        {
            Open(50f, 0f);
            CrossSection rail = Preset(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -300), new float3(0, 0, 300)), rail,
                RoadVerticalMode.ConstantSlopeGraded, TerraformContext.Game, out _, out _);
            float least = SectionClearance.Over(rail) + RoadEngineering.DeckDepth;
            Assert.That(least, Is.GreaterThan(RoadEngineering.MinClearance(rail.Class) + RoadEngineering.DeckDepth));
            RoadPlan Plan(float up) => RoadNetworkEditor.Plan(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game,
                shape: new RoadShape(BridgeStyle.Auto, math.ceil(least) + up, math.ceil(least) + up));
            Assert.That(Plan(-1.5f).Valid, Is.False, "through the wires");
            Assert.That(Plan(0.5f).Valid, Is.True);
        }

        [Test]
        public void AThinDeckPassesLowerOverAPathThanAViaduct()
        {
            Open(50f, 0f);
            CrossSection path = Preset(RoadPresets.Footpath);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -300), new float3(0, 0, 300)), path, RoadVerticalMode.FollowTerrain, TerraformContext.Game, out _, out _);
            float up = SectionClearance.Over(path) + 0.9f;
            RoadPlan Path(BridgeForm form) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-200, 0, 0), new float3(200, 0, 0)), path,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Viaduct, up, up) { BridgeForm = form });
            RoadPlan slab = Path(BridgeForm.ConcreteSlab), viaduct = Path(BridgeForm.Standard);
            Assert.That(slab.Valid, Is.True, slab.Issue + " " + slab.BridgeIssue.Kind);
            Assert.That(viaduct.Issue, Is.EqualTo(RoadPlan.Problem.Bridge), "its own deck is too deep, and the player is told by how much");
            Assert.That((viaduct.BridgeIssue.Kind, viaduct.BridgeIssue.Over), Is.EqualTo((BridgeIssueKind.LowClearance, ObstacleKind.Road)));
            Assert.That(viaduct.BridgeIssue.Short, Is.EqualTo(0.6f).Within(0.1f));
        }

        [Test]
        public void ARoadUnderAGirderKeepsClearOfItsDeepEnds()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Girder));
            (Entity e, RoadSegment road) = Segments()[0];
            List<RoadBridgeSpan> spans = Spans(e);
            RoadBridgeSpan long_ = spans[0];
            foreach (RoadBridgeSpan s in spans) if (s.T1 - s.T0 > long_.T1 - long_.T0) long_ = s;
            Assert.That(long_.Type, Is.EqualTo(BridgeType.Girder));
            float mid = (long_.T0 + long_.T1) * 0.5f, by = math.lerp(long_.T0, long_.T1, 0.05f);
            float DepthOf(float t) => road.Curve.Position(t).y - KeptBridges.LowestUnderside(Em, e, road, t, 0f);
            Assert.That(DepthOf(by), Is.GreaterThan(DepthOf(mid) + 0.5f), "deeper by the pier");
            Assert.That(road.Curve.Position(mid).y - KeptBridges.LowestUnderside(Em, e, road, mid, 20f), Is.GreaterThan(DepthOf(mid)), "the worst of a wide road's width");
        }

        [Test]
        public void AnElevatedRoadKeepsItsSpans()
        {
            Open(60f, -40f);
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated), Is.EqualTo(1));
            (Entity e, RoadSegment road) = Segments()[0];
            List<RoadBridgeSpan> spans = Spans(e);
            Assert.That(spans.Count, Is.GreaterThan(3));
            for (int i = 1; i < spans.Count; i++)
            {
                Assert.That(spans[i].T0, Is.EqualTo(spans[i - 1].T1).Within(1e-4f), "one bridge, pier to pier");
            }

            // The bridge spans the deep middle of the valley; the shallow ends are on embankments.
            Assert.That(spans[0].T0, Is.GreaterThan(0.2f));
            Assert.That(spans[spans.Count - 1].T1, Is.LessThan(0.8f));
            Assert.That(RoadNetworkEditor.BridgeSpans(Em, e).Count, Is.EqualTo(spans.Count));
        }

        [Test]
        public void ARoadUnderABridgeMayNotRunIntoAPier()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated);
            (Entity e, RoadSegment road) = Segments()[0];
            List<RoadBridgeSpan> spans = Spans(e);
            float pierX = road.Curve.Position(spans[spans.Count / 2].T0).x;
            float midX = road.Curve.Position((spans[spans.Count / 2].T0 + spans[spans.Count / 2].T1) * 0.5f).x;

            RoadPlan atPier = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(pierX, 0, -300), new float3(pierX, 0, 300)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            Assert.That(atPier.Issue, Is.EqualTo(RoadPlan.Problem.Pier));

            RoadPlan between = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(midX, 0, -300), new float3(midX, 0, 300)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            Assert.That(between.Valid, Is.True);
        }

        [Test]
        public void ANewBridgeKeepsItsPiersOffTheRoadBelow()
        {
            Open(60f, -40f);
            Build(Bezier3.Line(new float3(0, 0, -300), new float3(0, 0, 300)), RoadVerticalMode.FollowTerrain);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated);
            foreach ((Entity e, RoadSegment s) in Segments())
            {
                List<RoadBridgeSpan> spans = Spans(e);
                for (int i = 1; i < spans.Count; i++)
                {
                    float x = s.Curve.Position(spans[i].T0).x;
                    Assert.That(math.abs(x), Is.GreaterThan(6f + BridgeRules.Current.PierMargin - 0.5f), $"pier at x = {x} on the road below");
                }
            }
        }

        [Test]
        public void SplittingABridgeKeepsItsPiersWhereTheyWere()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated);
            (Entity e, RoadSegment road) = Segments()[0];
            var piers = new List<float>();
            foreach (RoadBridgeSpan s in Spans(e)) piers.Add(road.Curve.Position(s.T0).x);

            // A road ending on the approach splits the elevated road there.
            Build(Bezier3.Line(new float3(-300, 0, 0), new float3(-300, 0, 200)), RoadVerticalMode.FollowTerrain);
            var after = new List<float>();
            foreach ((Entity piece, RoadSegment s) in Segments())
            {
                foreach (RoadBridgeSpan span in Spans(piece)) after.Add(s.Curve.Position(span.T0).x);
            }

            after.Sort();
            Assert.That(after.Count, Is.EqualTo(piers.Count));
            for (int i = 0; i < piers.Count; i++)
            {
                Assert.That(after[i], Is.EqualTo(piers[i]).Within(0.5f));
            }
        }

        [Test]
        public void BridgesSurviveASave()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Arch));
            (Entity e, RoadSegment _) = Segments()[0];
            List<RoadBridgeSpan> spans = Spans(e);

            var sections = new SaveSection[] { new RoadSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            using var other = new World("Bridge Load World");
            WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());

            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadSegment), typeof(RoadBridgeSpan));
            using NativeArray<Entity> loaded = q.ToEntityArray(Allocator.Temp);
            Assert.That(loaded.Length, Is.EqualTo(1));
            DynamicBuffer<RoadBridgeSpan> back = other.EntityManager.GetBuffer<RoadBridgeSpan>(loaded[0]);
            Assert.That(back.Length, Is.EqualTo(spans.Count));
            Assert.That(back[0].T0, Is.EqualTo(spans[0].T0));
            Assert.That(back.Reinterpret<RoadBridgeSpan>()[spans.Count / 2].Type, Is.EqualTo(spans[spans.Count / 2].Type));
        }

        [Test]
        public void ASpansDesignAndPierAreSaved()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Arch));
            (Entity e, RoadSegment _) = Segments()[0];
            DynamicBuffer<RoadBridgeSpan> kept = Em.GetBuffer<RoadBridgeSpan>(e);
            RoadBridgeSpan span = kept[1];
            Assert.That((span.Form, span.Pier), Is.EqualTo((BridgeForm.Standard, BridgePierForm.Auto)));
            span.Form = (BridgeForm)200;   // a design of a newer game is kept as it is
            span.Pier = BridgePierForm.Portal;
            kept[1] = span;

            var sections = new SaveSection[] { new RoadSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            using var other = new World("Bridge Design Load World");
            WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());
            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadSegment), typeof(RoadBridgeSpan));
            using NativeArray<Entity> loaded = q.ToEntityArray(Allocator.Temp);
            DynamicBuffer<RoadBridgeSpan> back = other.EntityManager.GetBuffer<RoadBridgeSpan>(loaded[0]);
            Assert.That((back[1].Form, back[1].Pier), Is.EqualTo(((BridgeForm)200, BridgePierForm.Portal)));
            Assert.That((back[0].Form, back[0].Pier), Is.EqualTo((BridgeForm.Standard, BridgePierForm.Auto)));
        }

        [Test]
        public void AChosenArchSpansTheValley()
        {
            Open(60f, -40f);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game,
                shape: new RoadShape(BridgeStyle.Arch));
            Assert.That(plan.Valid, Is.True);
            Assert.That(plan.MainSpan.Type, Is.EqualTo(BridgeType.Arch));
            Assert.That(plan.MainSpan.Length, Is.GreaterThan(100f));

            RoadPlan auto = RoadNetworkEditor.Plan(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game);
            Assert.That(plan.Structures.Cost, Is.GreaterThan(auto.Structures.Cost), "a signature bridge costs more than a viaduct");
        }

        [Test]
        public void RoadEndsCanStandInTheAir()
        {
            Open(20f, 0f);
            var line = Bezier3.Line(new float3(-200, 0, 0), new float3(200, 0, 0));
            RoadPlan plan = RoadNetworkEditor.Plan(Em, line, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game,
                shape: new RoadShape(BridgeStyle.Auto, 12f, 12f));
            Assert.That(plan.Valid, Is.True);
            Assert.That(plan.StartHeight, Is.EqualTo(32f).Within(0.01f));
            Assert.That(plan.Structures.Length, Is.GreaterThan(380.0), "on structures from end to end");

            Assert.That(Build(line, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Auto, 12f, 12f)), Is.EqualTo(1));
            Assert.That(Segments()[0].segment.Curve.A.y, Is.EqualTo(32f).Within(0.01f));

            // Following the terrain ignores the height: its ends stay on the ground.
            RoadPlan follow = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-200, 0, 100), new float3(200, 0, 100)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, 12f, 12f));
            Assert.That(follow.StartHeight, Is.EqualTo(20f).Within(0.01f));
        }

        [Test]
        public void ABridgeIsWidenedAtItsDesignsPriceAndNoFurtherThanItTakes()
        {
            Open(20f, 0f);
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet), wider = RoadPresets.Get(RoadPresets.Avenue);
            Assume.That(wider.TotalWidth, Is.GreaterThan(street.TotalWidth + 1f));
            BridgeRules rules = BridgeRules.Current = BridgeRules.Default();
            BridgeFormSpec pony = rules.FormByKey("pony_truss");
            pony.MostWidth = wider.TotalWidth;
            RoadNetworkEditor.BuildRoad(Em, AcrossTheMiddle, street, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, out _, out _,
                shape: new RoadShape(BridgeStyle.Girder, 12f, 12f) { BridgeForm = BridgeForm.PonyTruss });
            Entity segment = Segments()[0].entity;
            DynamicBuffer<RoadBridgeSpan> spans = Em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            float extra = wider.TotalWidth - street.TotalWidth;
            double asTruss = 0.0, asPlain = 0.0;
            Assert.That(spans.Length, Is.GreaterThan(1));
            for (int i = 0; i < spans.Length; i++)
            {
                Assert.That(spans[i].Form, Is.EqualTo(BridgeForm.PonyTruss));
                float length = (spans[i].T1 - spans[i].T0) * 800f;
                asTruss += rules.SpanCost(spans[i].Type, length, extra, 12f, BridgeForm.PonyTruss, BridgeTraffic.Of(wider));
                asPlain += rules.SpanCost(BridgeType.Viaduct, length, extra, 12f);
            }

            double wide = BridgeUpkeep.Current.WideningPermille / 1000.0;
            (asTruss, asPlain) = (asTruss * wide, asPlain * wide);

            // The bill of the wider deck: every span at the truss's price, whatever the plain viaduct costs.
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, segment, wider), Is.Null);
            Assert.That(RoadNetworkEditor.PlanCrossSection(Em, segment, wider, TerraformContext.Game, out _, out RoadGrading.StructureResult bill), Is.True);
            Assert.That(bill.Cost, Is.EqualTo(asTruss).Within(0.01 * asTruss));
            Assert.That(asTruss, Is.GreaterThan(asPlain * 1.05), "the two prices can be told apart");

            // Wider than its trusses take, it is refused with by how much, and stays as it was.
            pony.MostWidth = street.TotalWidth + 0.5f;
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, segment, wider), Is.Not.Null);
            Assert.That(RoadNetworkEditor.PlanCrossSection(Em, segment, wider, TerraformContext.Game, out _, out _), Is.False);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, wider, TerraformContext.Game, out _), Is.False);
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, segment, street), Is.Null, "no wider than it is");
        }

        [Test]
        public void ADeckTooLowOverABuildingIsRefused()
        {
            Open(20f, 0f);
            Entity building = Em.CreateEntity(typeof(Core.Zoning.Building));
            Em.SetComponentData(building, new Core.Zoning.Building
            {
                Footprint = new Core.Zoning.Rect2(new float2(0f, 0f), new float2(0f, 1f), new float2(10f, 10f)),
                GroundLevel = 20f, Floors = 6, GroundFloorHeight = 4f, UpperFloorHeight = 3f, RoofHeight = 1f,
            });

            var line = Bezier3.Line(new float3(-200, 0, 0), new float3(200, 0, 0));
            RoadPlan low = RoadNetworkEditor.Plan(Em, line, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game,
                shape: new RoadShape(BridgeStyle.Auto, 12f, 12f));
            Assert.That(low.Issue, Is.EqualTo(RoadPlan.Problem.Bridge));
            Assert.That(low.BridgeIssue.Over, Is.EqualTo(ObstacleKind.Building));

            RoadPlan high = RoadNetworkEditor.Plan(Em, line, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game,
                shape: new RoadShape(BridgeStyle.Auto, 25f, 25f));
            Assert.That(high.Valid, Is.True);
        }

        /// <summary>A level elevated road <paramref name="up"/> metres over flat ground.</summary>
        static RoadShape Up(float up, BridgeStyle style = BridgeStyle.Auto) => new RoadShape(style, up, up);

        [Test]
        public void AViaductAlongAnAvenueStandsOffItsLanes()
        {
            Open(50f, 0f);
            CrossSection avenue = Preset(RoadPresets.Avenue);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0)), avenue, RoadVerticalMode.FollowTerrain, TerraformContext.Game, out _, out _);
            var along = Bezier3.Line(new float3(-280, 0, 10), new float3(280, 0, 10));
            RoadPlan plan = RoadNetworkEditor.Plan(Em, along, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: Up(12f));
            Assert.That(plan.Valid, Is.True, plan.Issue + " " + plan.BridgeIssue.Kind);
            Assert.That(plan.Bridges[0].Structures[0].Placed.Count, Is.GreaterThan(5));

            Assert.That(Build(along, RoadVerticalMode.ConstantSlopeElevated, Up(12f)), Is.EqualTo(1));
            (Entity e, RoadSegment road) = At(0f, 10f);
            var supports = new List<SupportBox>();
            BridgeSupports.Of(Em, e, road, SegmentCrossSection.HalfWidth(Em, e), supports);
            Assert.That(supports.Count, Is.GreaterThan(5));
            float kerb = avenue.CarriagewayEdges().y;
            foreach (SupportBox s in supports)
            {
                Assert.That(s.Placed, Is.True);
                Assert.That(math.abs(s.Plan.Centre.Y) > kerb || math.abs(s.Plan.Centre.Y) < 0.5f, Is.True, $"a leg at {s.Plan.Centre.Y} m from the avenue's middle");
            }

            // The placed piers come back from a save, and stay where they are when the viaduct is cut.
            int placed = Em.GetBuffer<RoadBridgePier>(e).Length;
            var sections = new SaveSection[] { new RoadSaveSection(), new BridgeSupportSaveSection() };
            using (var other = new World("Placed Pier Load World"))
            {
                WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
                using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadBridgePier));
                using NativeArray<Entity> loaded = q.ToEntityArray(Allocator.Temp);
                Assert.That(loaded.Length, Is.EqualTo(1));
                Assert.That(other.EntityManager.GetBuffer<RoadBridgePier>(loaded[0]).Length, Is.EqualTo(placed));
            }

            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(5f, 0f, 10f), 2f), Is.Not.EqualTo(Entity.Null));
            var after = new List<SupportBox>();
            foreach ((Entity piece, RoadSegment s) in Segments()) BridgeSupports.Of(Em, piece, s, SegmentCrossSection.HalfWidth(Em, piece), after);
            foreach (SupportBox s in supports) Assert.That(after.Exists(x => x.Placed && (x.Plan.Centre - s.Plan.Centre).Length() < 0.5f), Is.True);
        }

        [Test]
        public void AStreetAlongUnderAViaductKeepsClearOfItsPiers()
        {
            Open(50f, 0f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(12f));
            var onGround = new RoadShape { StartLevel = 50f, EndLevel = 50f }; // without a level its ends would join the viaduct over them
            RoadPlan Street(float z) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-300, 0, z), new float3(300, 0, z)), null, RoadVerticalMode.FollowTerrain, TerraformContext.Game, shape: onGround);
            Assert.That(Street(6f).Issue, Is.EqualTo(RoadPlan.Problem.Pier), "through every pier on the way");
            Assert.That(Street(40f).Valid, Is.True, "beside it");
        }

        [Test]
        public void AStreetUnderABridgeIsNotWidenedIntoItsPier()
        {
            Open(50f, 0f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(12f));
            (Entity e, RoadSegment road) = Segments()[0];
            List<RoadBridgeSpan> spans = Spans(e);
            float pier = road.Curve.Position(spans[spans.Count / 2].T0).x;
            CrossSection path = Preset(RoadPresets.Footpath), avenue = Preset(RoadPresets.Avenue);
            float x = pier + path.HalfWidth + 1f + BridgeRules.Current.PierMargin + 1f;
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(x, 0, -200), new float3(x, 0, 200)), path, RoadVerticalMode.FollowTerrain, TerraformContext.Game, out _, out _);
            Entity below = At(x, 150f).entity;
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, below, path), Is.Null);
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, below, avenue), Is.EqualTo(BridgeRefusals.PierUnder));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, below, avenue, TerraformContext.Game, out _), Is.False);
        }

        [Test]
        public void AnEndJoinsTheLevelChosenForIt()
        {
            Open(50f, 0f);
            Build(Bezier3.Line(new float3(-300, 0, 0), new float3(300, 0, 0)), RoadVerticalMode.FollowTerrain);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(15f));
            var levels = new List<RoadLevel>();
            var middle = new float3(0f, 0f, 0f);
            RoadNetworkEditor.LevelsAt(Em, middle, 0f, levels);
            Assert.That(levels.Count, Is.EqualTo(2));
            Assert.That(levels[0].Height, Is.EqualTo(50f).Within(0.5f));
            Assert.That(levels[1].Height, Is.EqualTo(65f).Within(0.5f));
            RoadNetworkEditor.LevelsAt(Em, middle, 30f, levels);
            Assert.That(levels.Count, Is.EqualTo(3), "and a new end over both");
            Assert.That(levels[2].Joins, Is.False);

            float EndOf(float? level, float up)
            {
                RoadShape shape = Up(up);
                shape.StartLevel = level;
                RoadPlan plan = RoadNetworkEditor.Plan(Em, Bezier3.Line(middle, new float3(0, 0, 300)), null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
                return plan.StartHeight;
            }

            Assert.That(EndOf(50f, 0f), Is.EqualTo(50f).Within(0.5f), "the street");
            Assert.That(EndOf(65f, 0f), Is.EqualTo(65f).Within(0.5f), "the viaduct, whatever the tool's height");
            Assert.That(EndOf(80f, 30f), Is.EqualTo(80f).Within(0.5f), "neither");
        }

        [Test]
        public void NothingJoinsTheMiddleOfAnArch()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Arch));
            (Entity e, RoadSegment _) = Segments()[0];
            RoadBridgeSpan arch = Spans(e).Find(s => s.Type == BridgeType.Arch);
            Assert.That(RoadNetworkEditor.BridgeSplitRefusal(Em, e, (arch.T0 + arch.T1) * 0.5f), Is.EqualTo(BridgeRefusals.NoJunction));
            Assert.That(RoadNetworkEditor.BridgeSplitRefusal(Em, e, arch.T0), Is.Null, "at its support");
            Assert.That(RoadNetworkEditor.BridgeSplitRefusal(Em, e, 0.05f), Is.Null, "on the approach");
        }

        [Test]
        public void ABridgeDoesNotEndOnABuilding()
        {
            Open(20f, 0f);
            Entity building = Em.CreateEntity(typeof(Core.Zoning.Building));
            Em.SetComponentData(building, new Core.Zoning.Building
            {
                Footprint = new Core.Zoning.Rect2(new float2(200f, 0f), new float2(0f, 1f), new float2(10f, 10f)),
                GroundLevel = 20f, Floors = 1, GroundFloorHeight = 4f, UpperFloorHeight = 3f, RoofHeight = 1f,
            });
            RoadPlan plan = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-200, 0, 0), new float3(200, 0, 0)), null, RoadVerticalMode.ConstantSlopeElevated,
                TerraformContext.Game, shape: Up(20f));
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Bridge));
            Assert.That(plan.BridgeIssue.Kind, Is.EqualTo(BridgeIssueKind.EndOnObstacle));
        }

        [Test]
        public void RoadsPassOverOrUnderAMonorailAndNeverThroughIt()
        {
            Open(50f, 0f);
            Entity line = MonorailEditor.AddLine(Em, MonorailCatalog.Straddle, new[] { new float3(0, 0, -300), new float3(0, 0, 300) }, null, 1, true, out string reason, out _);
            Assert.That(line, Is.Not.EqualTo(Entity.Null), reason);
            RoadPlan Road(float up) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-300, 0, 20), new float3(300, 0, 20)), null,
                up > 0f ? RoadVerticalMode.ConstantSlopeElevated : RoadVerticalMode.FollowTerrain, TerraformContext.Game, shape: Up(up));
            Assert.That(Road(0f).Valid, Is.True, "under the beam");
            Assert.That(Road(9f).PlatformReason, Is.EqualTo(OtherLines.RoadMeetsMonorail), "into the beam");
            RoadPlan low = Road(12f);
            Assert.That(low.BridgeIssue.Kind, Is.EqualTo(BridgeIssueKind.LowClearance), "into the trains");
            Assert.That(low.BridgeIssue.Over, Is.EqualTo(ObstacleKind.Line));
            Assert.That(Road(25f).Valid, Is.True, "over the trains");
        }

        [Test]
        public void AMonorailDoesNotRunThroughAViaduct()
        {
            Open(50f, 0f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(10f));
            string Line() => MonorailEditor.Check(Em, MonorailCatalog.Type(MonorailCatalog.Straddle), new[] { new float3(12, 0, -300), new float3(12, 0, 300) }, null, true, out _);
            Assert.That(Line(), Is.EqualTo(OtherLines.LineMeetsRoad));
            Assert.That(RoadNetworkEditor.Bulldoze(Em, Segments()[0].entity), Is.True);
            Assert.That(Line(), Is.Null);
        }

        [Test]
        public void ABridgeBetweenLowBanksClimbsOverTheChannelWhenAsked()
        {
            // The sea lies in the valley: water some 300 m wide between banks a few metres high.
            var map = MapDefinition.Create(2048f, 2048f, 8f);
            map.SeaLevel = 40f;
            MapSession.Open(new TerrainMap(map, new Bump(44f, -30f)), "Strait");
            float2 middle = default;
            Assume.That(MapSession.Current.IsWater(middle), Is.True);
            var across = Bezier3.Line(new float3(-900, 0, 0), new float3(900, 0, 0));
            RoadShape shape = default;
            RoadPlan flat = RoadNetworkEditor.Plan(Em, across, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
            Assert.That(flat.Issue, Is.EqualTo(RoadPlan.Problem.Bridge));
            Assert.That(flat.BridgeIssue.Over, Is.EqualTo(ObstacleKind.Channel));

            shape.Crest = true;
            RoadPlan crest = RoadNetworkEditor.Plan(Em, across, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
            Assert.That(crest.Valid, Is.True, crest.Issue + " " + crest.BridgeIssue.Kind);
            Assert.That(crest.Crest, Is.True);
            Assert.That(crest.Grade, Is.LessThanOrEqualTo(crest.MaxGrade + 0.001f));
            Assert.That(Build(across, RoadVerticalMode.ConstantSlopeElevated, shape), Is.EqualTo(crest.Underpass.Count + 1), "a piece between each two bends");
        }

        [TestCase(RampSlope.Auto)]
        [TestCase(RampSlope.Gentle)]
        [TestCase(RampSlope.Normal)]
        public void ARoadClimbsToARaisedEndAtTheSlopeChosen(RampSlope slope)
        {
            Open(50f, 0f);
            var shape = new RoadShape(BridgeStyle.Auto, 0f, 12f);
            shape.Tunnel.Ramps = slope;
            RoadPlan plan = RoadNetworkEditor.Plan(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
            Assert.That(plan.Valid, Is.True, plan.Issue + " " + plan.BridgeIssue.Kind);
            float chosen = slope == RampSlope.Gentle ? plan.Grades.Gentle : plan.MaxGrade;
            Assert.That(plan.Grade, slope == RampSlope.Auto ? Is.EqualTo(12f / 800f).Within(1e-3f) : Is.EqualTo(chosen * TunnelGrades.Share).Within(2e-3f));
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, shape), Is.EqualTo(slope == RampSlope.Auto ? 1 : 2), "the ramp, and the level part");
            foreach ((_, RoadSegment s) in Segments())
            {
                if (slope != RampSlope.Auto && s.Curve.A.x > -400f + 12f / (chosen * TunnelGrades.Share) - 1f) Assert.That(s.Curve.A.y, Is.EqualTo(s.Curve.D.y).Within(0.05f), "level at the top");
            }
        }

        [Test]
        public void AGentleCrestClimbsNoSteeperThanTheGentleSlope()
        {
            Open(50f, 0f);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -400), new float3(0, 0, 400)), Preset(RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current)),
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _), Is.EqualTo(1));
            RoadShape shape = default;
            shape.Crest = true;
            shape.Tunnel.Ramps = RampSlope.Gentle;
            RoadPlan over = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-900, 0, 0), new float3(900, 0, 0)), null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
            Assert.That(over.Valid, Is.True, over.Issue + " " + over.BridgeIssue.Kind);
            Assert.That(over.GradeSeparations, Is.EqualTo(1));
            Assert.That(over.Grade, Is.LessThanOrEqualTo(over.Grades.Gentle + 0.001f));
        }

        [Test]
        public void ARoadClimbsOverARailwayItMayNotCrossOnTheLevel()
        {
            Open(50f, 0f);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -400), new float3(0, 0, 400)), Preset(RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current)),
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _), Is.EqualTo(1));
            var across = Bezier3.Line(new float3(-500, 0, 0), new float3(500, 0, 0));
            RoadShape shape = default;
            Assert.That(RoadNetworkEditor.Plan(Em, across, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape).Issue, Is.EqualTo(RoadPlan.Problem.LevelCrossing));

            shape.Crest = true;
            RoadPlan over = RoadNetworkEditor.Plan(Em, across, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
            Assert.That(over.Valid, Is.True, over.Issue + " " + over.BridgeIssue.Kind);
            Assert.That(over.GradeSeparations, Is.EqualTo(1));
            Assert.That(over.Junctions, Is.EqualTo(0));
            Assert.That(over.Grade, Is.LessThanOrEqualTo(over.MaxGrade + 0.001f));
            Assert.That(Build(across, RoadVerticalMode.ConstantSlopeElevated, shape), Is.EqualTo(over.Underpass.Count + 1));
        }

        [Test]
        public void AJointInTheMiddleOfASpanPaysForItsSupport()
        {
            Open(50f, 0f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(12f));
            (Entity e, RoadSegment road) = Segments()[0];
            RoadBridgeSpan span = default;
            foreach (RoadBridgeSpan s in Spans(e))
            {
                if ((s.T1 - s.T0) * road.Length > 25f && s.T0 > 0.3f && s.T1 < 0.7f) { span = s; break; }
            }

            Assume.That(span.T1, Is.GreaterThan(0f));
            double Priced(float t)
            {
                float3 at = road.Curve.Position(t);
                RoadShape shape = Up(12f);
                shape.StartLevel = shape.EndLevel = at.y;
                return RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(at.x, at.y, at.z), new float3(at.x, at.y, at.z + 200f)), null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape).Structures.Cost;
            }

            Assert.That(Priced((span.T0 + span.T1) * 0.5f), Is.GreaterThanOrEqualTo(Priced(span.T0)), "with a support of its own, not without");
        }

        [Test]
        public void ARequestToTheStateKeepsTheLevelsAndTheCrest()
        {
            var shape = new RoadShape(BridgeStyle.Arch, 1f, 2f) { StartLevel = 61.5f, Crest = true, BridgeForm = BridgeForm.TiedArch, Piers = BridgePierForm.V };
            var asked = new OpenSquare.Commands.StateWorksCommand(AcrossTheMiddle, Preset(RoadPresets.Avenue), RoadVerticalMode.ConstantSlopeElevated, shape);
            using var bytes = new System.IO.MemoryStream();
            using var o = new System.IO.BinaryWriter(bytes);
            asked.WritePayload(o);
            o.Flush();
            OpenSquare.Commands.StateWorksCommand Read(byte[] from) =>
                (OpenSquare.Commands.StateWorksCommand)OpenSquare.Core.Politics.ProposalPayloads.Reader("state.works")(new System.IO.BinaryReader(new System.IO.MemoryStream(from)));
            RoadShape back = Read(bytes.ToArray()).Shape;
            Assert.That(back.StartLevel, Is.EqualTo(61.5f));
            Assert.That(back.EndLevel, Is.Null);
            Assert.That(back.Crest, Is.True);

            Assert.That((back.BridgeForm, back.Piers), Is.EqualTo((BridgeForm.TiedArch, BridgePierForm.V)));

            // One saved before the designs ends before them, one byte each; the levels are there.
            byte[] all = bytes.ToArray();
            back = Read(all[..^2]).Shape;
            Assert.That((back.BridgeForm, back.Piers), Is.EqualTo((BridgeForm.Standard, BridgePierForm.Auto)));
            Assert.That(back.StartLevel, Is.EqualTo(61.5f));
            Assert.That(back.Crest, Is.True);

            // One saved before the levels ends before those too: two flags with a height each, and the crest.
            back = Read(all[..^13]).Shape;
            Assert.That(back.StartLevel, Is.Null);
            Assert.That(back.Crest, Is.False);
            Assert.That(back.EndElevation, Is.EqualTo(2f));
        }

        [Test]
        public void TheGroundIsCutClearOfADeepSpan()
        {
            var profile = new[] { new float3(0, 10, 0), new float3(40, 10, 0), new float3(80, 10, 0) };
            float[] depths = RoadGrading.StructureDepths(profile, new[] { new BridgeSpan(0f, 80f, BridgeType.Girder, false) });
            Assert.That(depths[1], Is.EqualTo(BridgeRules.Current.DepthAt(BridgeType.Girder, 80f)).Within(1e-3f));
            Assert.That(depths[0], Is.EqualTo(BridgeRules.Current.DepthOverPier(BridgeType.Girder, 80f)).Within(1e-3f), "deeper over its supports");
            float[] arch = RoadGrading.StructureDepths(profile, new[] { new BridgeSpan(0f, 80f, BridgeType.Arch, false) });
            Assert.That(arch[0], Is.EqualTo(arch[1]), "it springs from the ground");
        }

        [Test]
        public void TheBankReachesTheAbutment()
        {
            Open(60f, -40f);
            Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated);
            (Entity e, RoadSegment road) = Segments()[0];
            float3 wall = road.Curve.Position(Spans(e)[0].T0);
            Assert.That(wall.y - MapSession.GroundHeight(wall.x - 2.5f, wall.z), Is.LessThan(0.6f), "behind the wall");
            Assert.That(wall.y - MapSession.GroundHeight(wall.x + 4f, wall.z), Is.GreaterThan(1f), "in front of it");
        }

        [Test]
        public void AFootbridgeClimbsOneInTwelve()
        {
            Open(50f, 0f);
            CrossSection path = Preset(RoadPresets.Footpath);
            RoadPlan Ramp(float length) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(0, 0, 0), new float3(length, 0, 0)), path,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, 0f, 20f));
            Assert.That(Ramp(200f).Issue, Is.EqualTo(RoadPlan.Problem.TooSteep), "10 % on a bridge");
            Assert.That(Ramp(250f).Valid, Is.True, "8 %");
        }

        [Test]
        public void AMaglevTakesNoSpanThatOpens()
        {
            Assert.That(RoadNetworkEditor.CanOpen(Preset(RoadPresets.LocalStreet)), Is.True);
            Assert.That(RoadNetworkEditor.CanOpen(Preset(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current))), Is.True);
            foreach (RailKind kind in System.Enum.GetValues(typeof(RailKind)))
            {
                if (RailRules.Current.LookOf(kind) == TrackLook.Ballasted) continue;
                Assert.That(RoadNetworkEditor.CanOpen(Preset(RailPresets.DefaultId(kind, 2, Electrification.None, RailRules.Current))), Is.False, kind.ToString());
            }
        }

        [Test]
        public void ARoadClimbsToAFixedBridgeWhereOneThatOpensWouldFitToo()
        {
            // Banks 7 m over the sea: high enough for the game to pick a span that opens, too low for the ships.
            var map = MapDefinition.Create(2048f, 2048f, 8f);
            map.SeaLevel = 40f;
            MapSession.Open(new TerrainMap(map, new Bump(47f, -33f)), "Strait");
            Assume.That(MapSession.Current.IsWater(float2.zero), Is.True);
            var across = Bezier3.Line(new float3(-900, 0, 0), new float3(900, 0, 0));
            RoadShape shape = default;
            shape.Crest = true;
            RoadPlan crest = RoadNetworkEditor.Plan(Em, across, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: shape);
            Assert.That(crest.Valid, Is.True, crest.Issue + " " + crest.BridgeIssue.Kind);
            Assert.That(crest.Crest, Is.True, "it climbs over the channel");
            Assert.That(Build(across, RoadVerticalMode.ConstantSlopeElevated, shape), Is.GreaterThan(0));
            foreach ((Entity e, RoadSegment _) in Segments())
            {
                foreach (RoadBridgeSpan s in Spans(e)) Assert.That(s.Type.IsMovable(), Is.False);
            }
        }

        [Test]
        public void APierKeepsOffThePlantedDeckOfAGreenBridge()
        {
            Open(60f, -40f);
            var green = new RoadShape(BridgeStyle.Viaduct) { BridgeForm = BridgeForm.GreenBridge };
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -300), new float3(0, 0, 300)), Preset(RoadPresets.Footpath),
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: green), Is.EqualTo(1));
            Entity path = Segments()[0].entity;
            float half = KeptBridges.DeckHalf(Em, path, SegmentCrossSection.HalfWidth(Em, path));
            Assume.That(half, Is.GreaterThanOrEqualTo(10f));

            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(15f)), Is.EqualTo(1));
            foreach ((Entity e, RoadSegment s) in Segments())
            {
                if (e == path) continue;
                foreach (RoadBridgeSpan span in Spans(e))
                {
                    foreach (float t in new[] { span.T0, span.T1 }) Assert.That(math.abs(s.Curve.Position(t).x), Is.GreaterThan(half), "no pier through its deck");
                }
            }
        }

        [Test]
        public void ALineOnABridgeWithOnePylonHasRoomByThatPylon()
        {
            BridgeRules.Current = null;
            var spans = new List<LineBridgeSpan>
            {
                new LineBridgeSpan { From = 0f, To = 50f, Type = BridgeType.Viaduct },
                new LineBridgeSpan { From = 50f, To = 250f, Type = BridgeType.CableStayed, Form = BridgeForm.OnePylon },
                new LineBridgeSpan { From = 250f, To = 300f, Type = BridgeType.Viaduct },
            };
            float tower = BridgeTowers.HeightAt(BridgeRules.Current, spans[1].Span, false);
            Assert.That(tower, Is.GreaterThan(20f));
            float Over(float along)
            {
                Assert.That(LineBridges.RoomAt(spans, along, 0f, out _, out float over), Is.True);
                return over;
            }

            Assert.That(Over(51f), Is.EqualTo(tower).Within(0.1f), "at the pylon");
            Assert.That(Over(150f), Is.EqualTo(tower * 0.5f).Within(0.5f), "the stays fall over the whole span");
            Assert.That(Over(249f), Is.LessThan(tower * 0.05f), "no pylon at the other end");
        }
    }
}
