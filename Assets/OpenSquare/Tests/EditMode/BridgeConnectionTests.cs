using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the parts of a built bridge mean to each other (#1765): the feet of its pier forms, the beams of its portals over a
    /// street, a second deck on its placed piers, its design and piers through a cut and a join and in a new bridge in its place,
    /// what a wider river, a railway of another system, a line's station and a boat make of it.
    /// </summary>
    public class BridgeConnectionTests
    {
        /// <summary>Ground at one height with a round hollow in the middle of the map.</summary>
        sealed class Hollow : IHeightSource
        {
            readonly float m_Base, m_Deep;

            public Hollow(float baseHeight, float deep)
            {
                m_Base = baseHeight;
                m_Deep = deep;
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
                    heights[(j << HeightTile.Shift) + i] = m_Base - m_Deep * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Bridge Connection Test World");
            BridgeUpkeepSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            BridgeUpkeepSession.Reset();
            MapSession.Close();
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            m_World.Dispose();
        }

        /// <summary>Flat land at 50 m, or with a hollow, and a sea under 40 m.</summary>
        static void Open(float ground = 50f, float deep = 0f)
        {
            MapDefinition map = MapDefinition.Create(2048f, 2048f, 8f);
            map.SeaLevel = 40f;
            MapSession.Open(new TerrainMap(map, new Hollow(ground, deep)), "Hollow");
        }

        static readonly Bezier3 AcrossTheMiddle = Line(-400f, 0f, 400f, 0f);

        static Bezier3 Line(float x0, float z0, float x1, float z1) => Bezier3.Line(new float3(x0, 0f, z0), new float3(x1, 0f, z1));

        static RoadShape Up(float up, BridgeStyle style = BridgeStyle.Auto, BridgeForm form = BridgeForm.Standard, BridgePierForm piers = BridgePierForm.Auto) =>
            new RoadShape(style, up, up) { BridgeForm = form, Piers = piers };

        int Build(in Bezier3 curve, RoadVerticalMode mode, RoadShape shape = default, CrossSection section = null) =>
            RoadNetworkEditor.BuildRoad(Em, curve, section, mode, TerraformContext.Game, out _, out _, shape: shape);

        RoadPlan Plan(in Bezier3 curve, RoadVerticalMode mode, RoadShape shape = default, CrossSection section = null) =>
            RoadNetworkEditor.Plan(Em, curve, section, mode, TerraformContext.Game, shape: shape);

        List<Entity> Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(all.ToArray());
        }

        /// <summary>The one bridge there is.</summary>
        Entity Bridge()
        {
            List<Entity> bridged = Segments().FindAll(e => Em.HasBuffer<RoadBridgeSpan>(e) && !RoadNetworkEditor.IsCarriedDeck(Em, e, out _));
            Assert.That(bridged.Count, Is.EqualTo(1));
            return bridged[0];
        }

        RoadSegment Data(Entity e) => Em.GetComponentData<RoadSegment>(e);

        List<SupportBox> Supports(Entity e)
        {
            var boxes = new List<SupportBox>();
            BridgeSupports.Of(Em, e, Data(e), SegmentCrossSection.HalfWidth(Em, e), boxes);
            return boxes;
        }

        List<OverheadDeck> Beams(Entity e)
        {
            var beams = new List<OverheadDeck>();
            BridgeSupports.Beams(Em, e, Data(e), SegmentCrossSection.HalfWidth(Em, e), beams);
            return beams;
        }

        List<RoadBridgeSpan> Spans(Entity e)
        {
            var spans = new List<RoadBridgeSpan>();
            foreach (RoadBridgeSpan s in Em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true)) spans.Add(s);
            return spans;
        }

        [Test]
        public void TwoColumnsAreTwoSupportsAndASteelTowerIsOne()
        {
            Open();
            int Count(BridgePierForm piers, out float widest)
            {
                Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(12f, BridgeStyle.Viaduct, piers: piers)), Is.EqualTo(1), piers.ToString());
                Entity e = Bridge();
                foreach (RoadBridgeSpan s in Spans(e)) Assert.That(s.Pier, Is.EqualTo(piers));
                List<SupportBox> supports = Supports(e);
                widest = 0f;
                foreach (SupportBox s in supports) widest = math.max(widest, s.Plan.HalfAcross);
                Assert.That(RoadNetworkEditor.Bulldoze(Em, e), Is.True);
                return supports.Count;
            }

            int walls = Count(BridgePierForm.Wall, out float wall), columns = Count(BridgePierForm.TwinColumn, out float column), towers = Count(BridgePierForm.SteelTower, out float tower);
            Assert.That(walls, Is.GreaterThan(10));
            Assert.That(columns, Is.EqualTo(2 * walls));
            Assert.That(column, Is.LessThan(wall));
            Assert.That(towers, Is.EqualTo(walls));
            Assert.That(tower, Is.GreaterThan(wall), "its legs lean out");
        }

        /// <summary>A viaduct 12 m up along the middle of a street without a median, so on portals over it.</summary>
        Entity OverAStreet()
        {
            Open();
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.FollowTerrain, section: RoadPresets.Get(RoadPresets.LocalStreet)), Is.EqualTo(1));
            RoadShape over = Up(12f);
            over.StartLevel = over.EndLevel = 62f; // without a level its ends would join the street under them
            Assert.That(Build(Line(-280f, 0f, 280f, 0f), RoadVerticalMode.ConstantSlopeElevated, over), Is.EqualTo(1), RoadNetworkEditor.LastRefusal.ToString());
            Entity bridge = Bridge();
            Assert.That(Em.HasBuffer<RoadBridgePier>(bridge), Is.True);
            foreach (RoadBridgePier p in Em.GetBuffer<RoadBridgePier>(bridge, isReadOnly: true)) Assert.That(p.Form, Is.EqualTo(PierForm.Portal));
            return bridge;
        }

        [Test]
        public void ARoadUnderAPortalClearsItsBeamAndNotOnlyTheDeck()
        {
            Entity bridge = OverAStreet();
            float beam = float.MaxValue;
            foreach (OverheadDeck b in Beams(bridge)) beam = math.min(beam, b.Underside);
            float deck = KeptBridges.LowestUnderside(Em, bridge, Data(bridge), 0.5f, 1f);
            Assert.That(beam, Is.LessThan(deck - 1f));
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            float needs = SectionClearance.Over(street);
            Assert.That(beam, Is.GreaterThanOrEqualTo(50f + needs - OverheadClearance.Tolerance), "the street it was built over");

            foreach (Entity e in Segments())
            {
                if (e != bridge) Assert.That(RoadNetworkEditor.Bulldoze(Em, e), Is.True);
            }

            RoadPlan At(float height) => Plan(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(height - 50f), street);
            float into = beam - needs + 0.5f;
            Assume.That(into + needs, Is.LessThan(deck), "clear of the deck itself");
            Assert.That(At(into).Issue, Is.EqualTo(RoadPlan.Problem.CrossingHeight));
            Assert.That(At(into).ClearanceShort, Is.EqualTo(0.5f).Within(0.1f));
            Assert.That(At(beam - needs - 0.3f).Issue, Is.Not.EqualTo(RoadPlan.Problem.CrossingHeight));
        }

        [Test]
        public void ASecondDeckStandsOnItsHostsPlacedPiers()
        {
            Entity bridge = OverAStreet();
            float3 middle = Data(bridge).Curve.Position(0.5f);
            new AddStructureDeckCommand(middle, RoadPresets.Get(RoadPresets.LocalStreet), StructureLevel.Beside, false, TerraformContext.Game).Apply(Em, 1);
            List<Entity> decks = BridgeOperations.DecksOn(Em, bridge);
            Assert.That(decks.Count, Is.EqualTo(1), "the command built it");
            SharedStructure share = Em.GetComponentData<SharedStructure>(decks[0]);
            int hung = 0;
            foreach (RoadBridgeSpan s in Spans(decks[0]))
            {
                float3 at = Data(decks[0]).Curve.Position(s.T0);
                if (!BridgeSupports.HostPier(Em, share, at, out RoadBridgePier pier, out _)) continue;
                Assert.That(pier.Form, Is.EqualTo(PierForm.Portal));
                foreach (SupportBox own in Supports(decks[0])) Assert.That(math.distance(new float2(own.Plan.Centre.X, own.Plan.Centre.Y), at.xz), Is.GreaterThan(2f), "no pier of its own there");
                hung++;
            }

            Assert.That(hung, Is.GreaterThan(3));
            Assert.That(Beams(decks[0]).Count, Is.GreaterThan(0), "the portals' beams go on under it");
        }

        [Test]
        public void ACutAndJoinedBridgeKeepsItsDesignAndItsPiers()
        {
            Open();
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.FollowTerrain, section: RoadPresets.Get(RoadPresets.Avenue)), Is.EqualTo(1));
            Assert.That(Build(Line(-280f, 10f, 280f, 10f), RoadVerticalMode.ConstantSlopeElevated, Up(12f, BridgeStyle.Viaduct, BridgeForm.RigidFrame, BridgePierForm.Hammerhead)), Is.EqualTo(1));
            Entity bridge = Bridge();
            List<RoadBridgeSpan> before = Spans(bridge);
            int piers = Em.GetBuffer<RoadBridgePier>(bridge).Length;
            Assert.That(piers, Is.GreaterThan(5));
            float3 at = Data(bridge).Curve.Position((before[before.Count / 2].T0 + before[before.Count / 2].T1) * 0.5f);
            Entity node = RoadNetworkEditor.NodeAt(Em, new float3(at.x, 0f, at.z), 2f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.Exists(bridge) && Spans(bridge).Count == before.Count, Is.False, "cut in two");

            Assert.That(RoadNetworkEditor.JoinAgain(Em, node), Is.True);
            bridge = Bridge();
            List<RoadBridgeSpan> after = Spans(bridge);
            Assert.That(after.Count, Is.EqualTo(before.Count));
            for (int i = 0; i < after.Count; i++)
            {
                Assert.That((after[i].Type, after[i].Form, after[i].Pier), Is.EqualTo((BridgeType.Viaduct, BridgeForm.RigidFrame, BridgePierForm.Hammerhead)));
                Assert.That(after[i].T0, Is.EqualTo(before[i].T0).Within(1e-3f));
            }

            Assert.That(Em.GetBuffer<RoadBridgePier>(bridge).Length, Is.EqualTo(piers));
        }

        [Test]
        public void ANewBridgeInItsPlaceMayBeOfAnotherDesignOnOtherPiers()
        {
            Open(60f, 18f);
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Viaduct)), Is.EqualTo(1));
            Entity road = Bridge();
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(Em, road);
            Assert.That((bridge.Form, bridge.Pier), Is.EqualTo((BridgeForm.Standard, BridgePierForm.Auto)));
            RoadNetworkEditor.BridgeReplacement plain = RoadNetworkEditor.PlanReplacement(Em, bridge, BridgeStyle.Viaduct);
            RoadNetworkEditor.BridgeReplacement frame = RoadNetworkEditor.PlanReplacement(Em, bridge, BridgeStyle.Viaduct, BridgeForm.RigidFrame, BridgePierForm.Tapered);
            Assert.That(plain.Refusal, Is.Null);
            Assert.That(frame.Refusal, Is.Null);
            Assert.That(frame.Form, Is.EqualTo(BridgeForm.RigidFrame));
            Assert.That(frame.Building.Total, Is.Not.EqualTo(plain.Building.Total));
            Assert.That(frame.Removal.Total, Is.EqualTo(plain.Removal.Total), "the same old bridge comes down");

            // A covered bridge carries no railway.
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current));
            Assert.That(RoadNetworkEditor.Bulldoze(Em, road), Is.True);
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, new RoadShape(BridgeStyle.Viaduct), rail), Is.EqualTo(1));
            Assert.That(RoadNetworkEditor.PlanReplacement(Em, BridgeOperations.BridgeOf(Em, Bridge()), BridgeStyle.Girder, BridgeForm.CoveredBridge).Refusal, Is.Not.Null);
        }

        [Test]
        public void ADesignThatMayNotCarryTheNewTrafficRefusesTheSection()
        {
            Open();
            CrossSection path = RoadPresets.Get(RoadPresets.Footpath);
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(12f, BridgeStyle.Viaduct, BridgeForm.TimberBeam), path), Is.EqualTo(1));
            Entity bridge = Bridge();
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 1, Electrification.Overhead, RailRules.Current));
            Assume.That((BridgeRules.Current.FormOf(BridgeType.Viaduct, BridgeForm.TimberBeam).Carries & BridgeTraffic.Of(rail)), Is.Not.EqualTo(BridgeTraffic.Of(rail)));
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, bridge, path), Is.Null);
            Assert.That(RoadNetworkEditor.BridgeSectionRefusal(Em, bridge, rail), Is.Not.Null);
        }

        [Test]
        public void ABridgeThatTurnsAlongTheWaterRaisesTheRiverForWhatIsBuilt()
        {
            // A lake of 276 m straight over it: a river for barges, 9.1 m clear over a channel of 80 m. The first bridge ends in the
            // water 20 m past it. Turning down the lake there the crossing is 368 m: 25 m clear, over a channel of 147 m that lies
            // over 134 m of the first bridge (BridgeCrestTests has the same lake without the roads).
            Open(44f, 17.2f);
            RoadShape level = Up(12f);
            level.StartLevel = level.EndLevel = 56f;
            RoadShape first = level;
            first.EndElevation = 56f - MapSession.GroundHeight(60f, 40f); // it ends over the lake's bed, not over a bank
            Assert.That(Build(Line(-400f, 40f, 60f, 40f), RoadVerticalMode.ConstantSlopeElevated, first), Is.EqualTo(1), RoadNetworkEditor.LastRefusal.ToString());
            Assert.That(RoadNetworkEditor.PlanReplacement(Em, BridgeOperations.BridgeOf(Em, Bridge()), BridgeStyle.Auto).Refusal, Is.Null, "a new bridge in its place spans the same river, not one as wide again");
            RoadPlan ahead = Plan(Line(60f, 40f, 400f, 40f), RoadVerticalMode.ConstantSlopeElevated, level);
            Assert.That(ahead.RiverRaised, Is.False, "straight on, as was reckoned with; " + Told(ahead));
            RoadPlan down = Plan(Line(60f, 40f, 60f, -400f), RoadVerticalMode.ConstantSlopeElevated, level);
            Assert.That(down.RiverRaised, Is.True, "down the lake it is a wider one, for higher ships; " + Told(down));

            string Told(RoadPlan plan)
            {
                string told = $"plan {plan.Issue}, starts at {plan.StartHeight:0.0} m, joint at {Data(Bridge()).Curve.D.y:0.0} m, first bridge {Data(Bridge()).Length:0} m long, its deck at 56 m";
                if (plan.Water == null) return told + ", no water found";
                foreach (BridgeObstacle o in plan.Water.Water) told += $"; {o.Kind} at {o.From:0}-{o.To:0} m, {o.To - o.From:0} m wide, clear up to {o.Top:0.0} m";
                return told;
            }
        }

        [Test]
        public void ARailwayMayEndOverAnothersTrackButNotOnIt()
        {
            Open();
            CrossSection commuter = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current));
            CrossSection metro = RoadPresets.Get(RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current));
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.FollowTerrain, section: commuter), Is.EqualTo(1));
            RoadPlan From(float height)
            {
                RoadShape shape = Up(height - 50f);
                shape.StartLevel = height;
                return Plan(Line(0f, 0f, 0f, 400f), RoadVerticalMode.ConstantSlopeElevated, shape, metro);
            }

            Assert.That(From(50f).Issue, Is.EqualTo(RoadPlan.Problem.SystemsApart));
            Assert.That(From(65f).Issue, Is.Not.EqualTo(RoadPlan.Problem.SystemsApart), "a level of its own");
        }

        [Test]
        public void ALinesStationStandsInTheWayAtTheHeightsItFills()
        {
            var raised = new List<OtherLineSolid> { new OtherLineSolid { Kind = OtherLineKind.Monorail, Foot = new Rect2(float2.zero, new float2(0f, 1f), new float2(10f, 30f)), Bottom = 57f, Top = 65f } };
            Assert.That(OtherLines.RoadMeets(raised, new float3(0f, 50f, 0f), 5f, 5.5f, false), Is.Null, "under it");
            Assert.That(OtherLines.RoadMeets(raised, new float3(0f, 53f, 0f), 5f, 5.5f, false), Is.EqualTo(OtherLineKind.Monorail));
            Assert.That(OtherLines.RoadMeets(raised, new float3(0f, 65.5f, 0f), 5f, 5.5f, true), Is.Null, "a bridge over it, whose own depth is the bridge's to clear");
            Assert.That(OtherLines.RoadMeets(raised, new float3(0f, 65.5f, 0f), 5f, 5.5f, false), Is.EqualTo(OtherLineKind.Monorail), "a road's bed is in its roof");
            Assert.That(OtherLines.RoadMeets(raised, new float3(15.5f, 53f, 0f), 5f, 5.5f, false), Is.Null, "beside it");
        }

        [Test]
        public void AStationIsNotPutIntoABridgeNorItsPier()
        {
            Open();
            Assert.That(Build(AcrossTheMiddle, RoadVerticalMode.ConstantSlopeElevated, Up(12f)), Is.EqualTo(1));
            Entity bridge = Bridge();
            List<RoadBridgeSpan> spans = Spans(bridge);
            RoadBridgeSpan span = spans[spans.Count / 2];
            string Station(float t, float z, float bottom, float top) => OtherLines.RoadRefusal(Em, new List<OtherLineSolid>
            {
                new OtherLineSolid { Kind = OtherLineKind.CableCar, Foot = new Rect2(new float2(Data(bridge).Curve.Position(t).x, z), new float2(0f, 1f), new float2(3f, 3f)), Bottom = bottom, Top = top },
            });
            Assert.That(Station(span.T0, 0f, float.MinValue, 53f), Is.EqualTo(OtherLines.LineMeetsPier));
            float middle = (span.T0 + span.T1) * 0.5f;
            Assert.That(Station(middle, 0f, float.MinValue, 53f), Is.Null, "between two piers, under the deck");
            Assert.That(Station(middle, 0f, float.MinValue, 64f), Is.EqualTo(OtherLines.LineMeetsRoad));
            Assert.That(Station(middle, 0f, 75f, 80f), Is.Null, "over what drives there");
            Assert.That(Station(middle, 60f, float.MinValue, 80f), Is.Null, "beside it");
        }

        [Test]
        public void BoatsPassUnderACableCarAndAMonorail()
        {
            // A pond 150 m across.
            Open(44f, 6f);
            Assume.That(MapSession.Current.IsWater(float2.zero), Is.True);
            var crossings = new List<WaterwayCrossing>();
            OtherLines.AddBeams(Em, MapSession.Current, crossings);
            Assert.That(crossings, Is.Empty);

            RopewayType gondola = RopewayCatalog.Type(RopewayCatalog.Gondola);
            List<OtherLinePart> parts = OtherLines.Of(gondola, new List<RopewaySupport> { new RopewaySupport { X = -250f, Y = 80f }, new RopewaySupport { X = 250f, Y = 80f } });
            OtherLines.AddBeams(parts, MapSession.Current, crossings);
            Assert.That(crossings.Count, Is.InRange(10, 25), "over the water alone, in short parts");
            float lowest = float.MaxValue;
            foreach (WaterwayCrossing c in crossings) lowest = math.min(lowest, c.Clearance);
            Assert.That(lowest, Is.LessThanOrEqualTo(80f - gondola.StationRopeHeight - 40f));
            Assert.That(lowest, Is.EqualTo(80f - gondola.SagRatio * 500f - gondola.StationRopeHeight - 40f).Within(0.5f), "from the water to the cabins, where the rope hangs lowest");

            MonorailType straddle = MonorailCatalog.Type(MonorailCatalog.Straddle);
            crossings.Clear();
            OtherLines.AddBeams(OtherLines.Of(straddle, new List<MonorailSupport> { new MonorailSupport { X = -250f, Y = 60f }, new MonorailSupport { X = 250f, Y = 60f } }, null), MapSession.Current, crossings);
            Assert.That(crossings.Count, Is.GreaterThan(10));
            foreach (WaterwayCrossing c in crossings) Assert.That(c.Clearance, Is.EqualTo(18.5f).Within(0.1f), "to the underside of the beam");
        }
    }
}
