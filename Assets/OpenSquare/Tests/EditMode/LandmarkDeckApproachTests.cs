using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Approaches built on from a landmark's deck ends (issue #925): the ends as
    /// the tools see them, at their height and heading; the cross-section a deck
    /// end offers; a road and a railway built from two deck ends one over the
    /// other each joining its own; the joint kept or cut when the landmark moves
    /// or goes; and a real map's streets joined to the decks.
    /// </summary>
    public class LandmarkDeckApproachTests
    {
        const string Bridge = @"id = ""bridge""
name = ""A bridge""
type = ""landmark""
model = ""model.glb""
width_m = 30.0
depth_m = 600.0
height_m = 40.0

[deck-road]
network = ""road""
preset = ""core.motorway""
lanes = [3, 3]
utilities = [""water:300""]
line = [[0.0, 30.0, -300.0], [0.0, 33.0, 0.0], [0.0, 30.0, 300.0]]

[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
gauge_mm = 1668
line = [[0.0, 22.0, -300.0], [0.0, 22.0, 270.0]]
";

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Deck Approach Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        static AssetDefinition Definition() => AssetDefinition.Parse(Bridge);

        LandmarkDeckEnd EndAt(TrackNetwork network, float z)
        {
            foreach (LandmarkDeckEnd end in RoadNetworkEditor.LandmarkDeckEnds(Em))
            {
                if (end.Network == network && math.abs(end.Position.z - z) < 0.5f) return end;
            }

            Assert.Fail($"no {network} deck end at z = {z}");
            return default;
        }

        int SegmentsAt(Entity node) => Em.GetBuffer<NodeSegment>(node).Length;

        /// <summary>Builds a road as the road tool does, its free end <paramref name="endElevation"/> above the ground.</summary>
        static int Build(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, float endElevation = 0f) =>
            RoadNetworkEditor.BuildRoad(em, curve, section, mode, TerraformContext.ScenarioEditor, out _, out _, null, TunnelLayout.Auto,
                new RoadShape(BridgeStyle.Auto, 0f, endElevation));

        [Test]
        public void ADecksEndsAreListedAtTheirHeightHeadingOut()
        {
            RoadNetworkEditor.BuildLandmarkDecks(Em, 1, Definition(), float2.zero, 0f, 0f);
            List<LandmarkDeckEnd> ends = RoadNetworkEditor.LandmarkDeckEnds(Em);
            Assert.That(ends.Count, Is.EqualTo(4), "the road's two ends and the railway's two, not the road's crest");
            LandmarkDeckEnd north = EndAt(TrackNetwork.Road, -300f);
            Assert.That(north.Position.y, Is.EqualTo(30f).Within(0.01f));
            Assert.That(north.Heading.z, Is.EqualTo(-1f).Within(0.01f), "out of the deck, northwards");
            Assert.That(north.Free, Is.True);
            Assert.That(north.Path, Is.False);
            Assert.That(north.AssetId, Is.EqualTo(1));
            LandmarkDeckEnd track = EndAt(TrackNetwork.Rail, 270f);
            Assert.That(track.Position.y, Is.EqualTo(22f).Within(0.01f));
            Assert.That(track.Heading.z, Is.EqualTo(1f).Within(0.01f));
        }

        [Test]
        public void ADeckEndOffersItsOwnPresetLanesGaugeAndPower()
        {
            AssetDefinition bridge = Definition();
            TrafficSides sides = GameSetup.Current.TrafficSides;
            CrossSection road = RoadNetworkEditor.DeckApproachSection(bridge.Decks[0], sides);
            Assert.That(road, Is.Not.Null);
            Assert.That(road.Network, Is.EqualTo(TrackNetwork.Road));
            Assert.That(road.Count(LaneType.Driving, LaneDirection.Forward), Is.EqualTo(3));
            Assert.That(road.Count(LaneType.Driving, LaneDirection.Backward), Is.EqualTo(3));
            Assert.That(road.Modules, Is.Empty, "not the lines the deck carries");
            Assert.That(road.SpeedLimit, Is.EqualTo(RoadPresets.Get("core.motorway").SpeedLimit).Within(0.01f), "the preset's limit, not the structure's");

            CrossSection rail = RoadNetworkEditor.DeckApproachSection(bridge.Decks[1], sides);
            Assert.That(rail, Is.Not.Null);
            Assert.That(rail.Network, Is.EqualTo(TrackNetwork.Rail));
            Assert.That(rail.TrackGaugeMm, Is.EqualTo(1668));
            Assert.That((rail.Overhead & OverheadWires.RailCatenary) != 0, Is.True);

            Assert.That(RoadNetworkEditor.SameApproach(road, road.Clone()), Is.True);
            Assert.That(RoadNetworkEditor.SameApproach(road, rail), Is.False);
            Assert.That(RoadNetworkEditor.SameApproach(RoadNetworkEditor.DefaultCrossSection(), road), Is.False, "the tool takes the deck's");

            // Placed, the deck end offers the same (its asset not in the catalogue: what the deck was built with, without its lines).
            RoadNetworkEditor.BuildLandmarkDecks(Em, 2, bridge, float2.zero, 0f, 0f);
            CrossSection offered = RoadNetworkEditor.DeckApproachSection(Em, EndAt(TrackNetwork.Road, -300f));
            Assert.That(offered.Count(LaneType.Driving, LaneDirection.Forward), Is.EqualTo(3));
            Assert.That(offered.Modules, Is.Empty);
        }

        [Test]
        public void ARoadAndARailwayBuiltOnFromStackedDeckEndsEachJoinTheirOwn()
        {
            AssetDefinition bridge = Definition();
            TrafficSides sides = GameSetup.Current.TrafficSides;
            foreach (bool railway in new[] { false, true })
            {
                TearDown();
                SetUp();
                RoadNetworkEditor.BuildLandmarkDecks(Em, 3, bridge, float2.zero, 0f, 0f);
                LandmarkDeckEnd road = EndAt(TrackNetwork.Road, -300f);
                LandmarkDeckEnd track = EndAt(TrackNetwork.Rail, -300f);
                Assert.That(math.distance(road.Position.xz, track.Position.xz), Is.LessThan(0.01f), "one over the other");

                // The tool's approach: from the deck's end, at its height, along its heading, a viaduct on to the north.
                LandmarkDeckEnd from = railway ? track : road;
                CrossSection section = RoadNetworkEditor.DeckApproachSection(bridge.Decks[railway ? 1 : 0], sides);
                float3 far = new float3(-150f, 0f, -1000f);
                var handles = DeckEnds.Handles((from.Position.x, from.Position.z), (from.Heading.x, from.Heading.z), (far.x, far.z), null);
                var curve = new Bezier3(from.Position, new float3((float)handles.B.X, from.Position.y, (float)handles.B.Z),
                    new float3((float)handles.C.X, from.Position.y, (float)handles.C.Z), far);
                Assert.That(Build(Em, curve, section, RoadVerticalMode.ConstantSlopeElevated, from.Position.y), Is.GreaterThan(0), railway ? "railway" : "road");
                Assert.That(SegmentsAt(from.Node), Is.EqualTo(2), railway ? "the railway's approach joins the railway deck" : "the road's joins the road deck");
                Assert.That(SegmentsAt((railway ? road : track).Node), Is.EqualTo(1), "not the other deck's end");

                // An ordinary road or railway, leaving the deck straight on.
                Entity approach = Entity.Null;
                foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(from.Node))
                {
                    if (!RoadNetworkEditor.IsLandmarkDeck(Em, s.Segment)) approach = s.Segment;
                }

                Assert.That(approach, Is.Not.EqualTo(Entity.Null));
                RoadSegment built = Em.GetComponentData<RoadSegment>(approach);
                Assert.That(built.Vertical, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated), "a viaduct from the deck");
                Assert.That(SegmentCrossSection.Read(Em, approach).Network, Is.EqualTo(from.Network));
                float3 leaving = built.Start == from.Node ? built.Curve.Direction(0f) : -built.Curve.Direction(1f);
                Assert.That(math.dot(leaving, from.Heading), Is.GreaterThan(0.99f), "at the deck's heading");
            }
        }

        /// <summary>The bridge placed at x, with a road approach built on from its north end; returns the approach's segment.</summary>
        Entity PlaceWithApproach(int id, float x)
        {
            AssetDefinition bridge = Definition();
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, bridge, new float2(x, 0f), 0f, 0f);
            LandmarkDeckEnd road = EndAt(TrackNetwork.Road, -300f);
            CrossSection section = RoadNetworkEditor.DeckApproachSection(bridge.Decks[0], GameSetup.Current.TrafficSides);
            Assert.That(Build(Em, Bezier3.Line(road.Position, new float3(x, 0f, -1000f)), section, RoadVerticalMode.ConstantSlopeElevated, 30f), Is.GreaterThan(0));
            Assert.That(SegmentsAt(road.Node), Is.EqualTo(2));
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(road.Node))
            {
                if (!RoadNetworkEditor.IsLandmarkDeck(Em, s.Segment)) return s.Segment;
            }

            return Entity.Null;
        }

        /// <summary>Moves the bridge's decks as <see cref="MovePlacedAssetCommand"/> does: taken out, put in again where it now stands.</summary>
        void MoveDecks(int id, float2 to, float yaw)
        {
            RoadNetworkEditor.RemoveLandmarkDecks(Em, new HashSet<int> { id });
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, Definition(), to, yaw, 0f);
        }

        Entity ApproachDeckEnd(Entity approach)
        {
            RoadSegment s = Em.GetComponentData<RoadSegment>(approach);
            return Em.GetComponentData<RoadNode>(s.Start).Position.z > Em.GetComponentData<RoadNode>(s.End).Position.z ? s.Start : s.End;
        }

        [Test]
        public void MovingTheLandmarkAFewMetresKeepsTheJoint()
        {
            Entity approach = PlaceWithApproach(4, 0f);
            MoveDecks(4, new float2(3f, 2f), 0f);
            Assert.That(Em.Exists(approach), Is.True);
            Entity joint = ApproachDeckEnd(approach);
            Assert.That(SegmentsAt(joint), Is.EqualTo(2), "the moved deck joins the approach again");
            int decks = 0;
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(joint))
            {
                if (RoadNetworkEditor.IsLandmarkDeck(Em, s.Segment)) decks++;
            }

            Assert.That(decks, Is.EqualTo(1));
        }

        [Test]
        public void MovingTheLandmarkAwayCutsTheJointCleanly()
        {
            Entity approach = PlaceWithApproach(5, 0f);
            MoveDecks(5, new float2(200f, 0f), 0f);
            Assert.That(Em.Exists(approach), Is.True, "the approach stays, an ordinary road");
            Entity joint = ApproachDeckEnd(approach);
            Assert.That(SegmentsAt(joint), Is.EqualTo(1), "its end is its own again");
            Assert.That(Em.GetComponentData<RoadNode>(joint).Position.y, Is.EqualTo(30f).Within(0.01f), "where it was, at its height");
            foreach (LandmarkDeckEnd end in RoadNetworkEditor.LandmarkDeckEnds(Em)) Assert.That(end.Free, Is.True, "the moved decks join nothing");
            Assert.That(Count<RoadNode>(), Is.EqualTo(2 + 5), "the approach's two and the moved decks' five: none left behind");
            AssertNoLooseNodes();
        }

        [Test]
        public void RemovingTheLandmarkCutsTheJointCleanly()
        {
            Entity approach = PlaceWithApproach(6, 0f);
            RoadNetworkEditor.RemoveLandmarkDecks(Em, new HashSet<int> { 6 });
            Assert.That(Em.Exists(approach), Is.True);
            Assert.That(SegmentsAt(ApproachDeckEnd(approach)), Is.EqualTo(1));
            Assert.That(RoadNetworkEditor.LandmarkDeckEnds(Em), Is.Empty);
            AssertNoLooseNodes();

            // Placed again where it stood, it joins the approach again.
            RoadNetworkEditor.BuildLandmarkDecks(Em, 7, Definition(), float2.zero, 0f, 0f);
            Assert.That(SegmentsAt(ApproachDeckEnd(approach)), Is.EqualTo(2));
        }

        int Count<T>()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount();
        }

        void AssertNoLooseNodes()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>(), ComponentType.ReadOnly<NodeSegment>());
            using NativeArray<Entity> nodes = q.ToEntityArray(Allocator.Temp);
            foreach (Entity node in nodes) Assert.That(SegmentsAt(node), Is.GreaterThan(0), "no node is left with nothing");
        }

        /// <summary>The road tool's plan of a road drawn from <paramref name="from"/> on the ground to the deck end, keeping to the ground.</summary>
        RoadPlan PlanTo(float3 from, LandmarkDeckEnd end, CrossSection section) =>
            RoadNetworkEditor.Plan(Em, Bezier3.Line(from, end.Position), section, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);

        /// <summary>The segment built up to the deck end, not the deck's own.</summary>
        Entity ApproachAt(Entity node)
        {
            foreach (NodeSegment s in Em.GetBuffer<NodeSegment>(node))
            {
                if (!RoadNetworkEditor.IsLandmarkDeck(Em, s.Segment)) return s.Segment;
            }

            return Entity.Null;
        }

        [Test]
        public void ARoadDrawnFromTheGroundToADeckEndInTheAirRisesOnAViaductToIt()
        {
            AssetDefinition bridge = Definition();
            RoadNetworkEditor.BuildLandmarkDecks(Em, 10, bridge, float2.zero, 0f, 0f);
            LandmarkDeckEnd north = EndAt(TrackNetwork.Road, -300f);
            CrossSection section = RoadNetworkEditor.DeckApproachSection(bridge.Decks[0], GameSetup.Current.TrafficSides);

            // Too short to climb the deck's 30 m within the road's grade: refused before the click, saying how long it must be.
            var near = new float3(0f, 0f, -340f);
            RoadPlan steep = PlanTo(near, north, section);
            Assert.That(steep.Ramp, Is.True, "elevated where high, whatever mode it is drawn in");
            Assert.That(steep.Issue, Is.EqualTo(RoadPlan.Problem.TooSteep));
            Assert.That(steep.LeastLength, Is.EqualTo(30f / steep.MaxGrade).Within(1f));
            Assert.That(Build(Em, Bezier3.Line(near, north.Position), section, RoadVerticalMode.FollowTerrain), Is.EqualTo(0));
            Assert.That(SegmentsAt(north.Node), Is.EqualTo(1), "nothing built");

            // Long enough (north-west, inside the map): on the ground where it starts, on a viaduct as it nears the deck.
            float run = math.max(200f, 1.25f * 30f / steep.MaxGrade);
            Assume.That(run, Is.LessThan(1000f), "the road's grade limit leaves room on the test map");
            float3 far = north.Position + math.normalize(new float3(-1f, 0f, -1f)) * run;
            far.y = 0f;
            RoadPlan plan = PlanTo(far, north, section);
            Assert.That(plan.Valid, Is.True, plan.Issue.ToString());
            Assert.That(plan.Ramp, Is.True);
            Assert.That(plan.Mode, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated), "the preview and the price are the viaduct's");
            Assert.That(plan.EndHeight, Is.EqualTo(30f).Within(0.01f), "at the deck's height");
            Assert.That(plan.OnStructure[0], Is.False, "on the ground where it starts");
            Assert.That(plan.OnStructure[plan.OnStructure.Count - 1], Is.True, "on a viaduct as it nears the deck");
            Assert.That(plan.Structures.Length, Is.GreaterThan(0.0));

            Assert.That(Build(Em, Bezier3.Line(far, north.Position), section, RoadVerticalMode.FollowTerrain), Is.GreaterThan(0));
            Assert.That(SegmentsAt(north.Node), Is.EqualTo(2), "joined to the deck's end");
            Entity approach = ApproachAt(north.Node);
            Assert.That(approach, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<RoadSegment>(approach).Vertical, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated));
        }

        [Test]
        public void ARailwayDrawnToADeckEndInTheAirKeepsToItsKindsGrade()
        {
            AssetDefinition bridge = Definition();
            RoadNetworkEditor.BuildLandmarkDecks(Em, 11, bridge, float2.zero, 0f, 0f);
            LandmarkDeckEnd track = EndAt(TrackNetwork.Rail, -300f);
            CrossSection section = RoadNetworkEditor.DeckApproachSection(bridge.Decks[1], GameSetup.Current.TrafficSides);

            // 22 m up over 300 m is far steeper than a heavy railway climbs (a road could): refused, with the length it needs.
            RoadPlan plan = PlanTo(new float3(0f, 0f, -600f), track, section);
            Assert.That(plan.Railway, Is.True);
            Assert.That(plan.Ramp, Is.True);
            Assert.That(plan.MaxGrade, Is.LessThan(0.05f), "a heavy railway's limit, not a road's");
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.TooSteep));
            Assert.That(plan.LeastLength, Is.EqualTo(22f / plan.MaxGrade).Within(1f));
        }

        const string Tunnel = @"id = ""tunnel""
name = ""A tunnel""
type = ""landmark""
model = ""model.glb""
width_m = 20.0
depth_m = 400.0
height_m = 10.0

[deck-road]
network = ""road""
preset = ""core.motorway""
lanes = [2, 2]
line = [[0.0, -20.0, -200.0], [0.0, -20.0, 200.0]]
";

        [Test]
        public void ARoadDrawnToADeckEndUnderTheGroundComesOutOfATunnel()
        {
            RoadNetworkEditor.BuildLandmarkDecks(Em, 12, AssetDefinition.Parse(Tunnel), float2.zero, 0f, 0f);
            LandmarkDeckEnd north = EndAt(TrackNetwork.Road, -200f);
            Assert.That(north.Position.y, Is.EqualTo(-20f).Within(0.01f), "a deck that never comes above the ground keeps its ends");
            Assert.That(DeckEnds.Buried(north.Position.y, 0.0), Is.True);
            CrossSection section = RoadNetworkEditor.DeckApproachSection(Em, north);
            RoadPlan plan = PlanTo(new float3(0f, 0f, -900f), north, section);
            Assert.That(plan.TunnelRamp, Is.True);
            Assert.That(plan.Ramp, Is.False);
            Assert.That(plan.Mode, Is.EqualTo(RoadVerticalMode.ConstantSlopeTunnel), "in a tunnel where deep, whatever mode it is drawn in");
            Assert.That(plan.EndHeight, Is.EqualTo(-20f).Within(0.01f), "at the deck's height");
            Assert.That(plan.StartHeight, Is.EqualTo(0f).Within(0.01f), "its free end on the ground");
        }

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        [Test]
        public void AnImportedCarriagewayDoesNotTurnBackIntoTheOtherAtADecksEnd()
        {
            RoadNetworkEditor.BuildLandmarkDecks(Em, 8, Definition(), float2.zero, 0f, 0f);
            LandmarkDeckEnd north = EndAt(TrackNetwork.Road, -300f);
            // OpenStreetMap's two carriageways, each on its own half of the bridge: they meet only on the deck, which is one road.
            var positions = new Dictionary<long, NVector2>
            {
                [1] = new NVector2(-6f, -1000f), [2] = new NVector2(-6f, -310f), [3] = new NVector2(6f, -310f), [4] = new NVector2(6f, -1000f),
            };
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (10L, Street("highway", "motorway", "oneway", "yes"), new long[] { 1, 2 }), (11L, Street("highway", "motorway", "oneway", "yes"), new long[] { 3, 4 }),
            };
            new ImportStreetsCommand(OsmStreetNetwork.FromWays(ways, positions, new NVector2(-1020f, -1020f), new NVector2(1020f, 1020f))).Apply(Em, 0);
            Assume.That(SegmentsAt(north.Node), Is.EqualTo(3), "the deck and both carriageways");
            var rules = new List<JunctionLaneRule>();
            LaneConnectionEditor.GetRules(Em, north.Node, rules);
            Assert.That(rules, Has.Count.EqualTo(1), "only the turn back is barred, not those to and from the deck");
            Assert.That(rules[0].Kind, Is.EqualTo(LaneRuleKind.Disconnect));
            Assert.That(rules[0].FromSegment, Is.Not.EqualTo(north.Segment));
            Assert.That(rules[0].ToSegment, Is.Not.EqualTo(north.Segment));
        }

        [Test]
        public void AMapImportLeavesOutTheStreetTheDeckIsAndJoinsItsApproach()
        {
            RoadNetworkEditor.BuildLandmarkDecks(Em, 8, Definition(), float2.zero, 0f, 0f);
            LandmarkDeckEnd north = EndAt(TrackNetwork.Road, -300f);
            int deckSegments = 0;
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>())) deckSegments = q.CalculateEntityCount();

            // OpenStreetMap's bridge, along the deck, and its approach on the ground, mapped ending 10 m short of the deck's end.
            var positions = new Dictionary<long, NVector2>
            {
                [1] = new NVector2(0f, -295f), [2] = new NVector2(1f, 0f), [3] = new NVector2(0f, 295f),
                [4] = new NVector2(1f, -310f), [5] = new NVector2(0f, -1000f),
            };
            var ways = new List<(long, OsmStreetProfile, long[])>
            {
                (10L, Street("highway", "motorway", "bridge", "yes", "layer", "1"), new long[] { 1, 2, 3 }),
                (11L, Street("highway", "motorway"), new long[] { 4, 5 }),
            };
            OsmStreetNetwork network = OsmStreetNetwork.FromWays(ways, positions, new NVector2(-1020f, -1020f), new NVector2(1020f, 1020f));
            var command = new ImportStreetsCommand(network);
            command.Apply(Em, 0);

            Assert.That(command.Carried, Is.GreaterThan(0), "the bridge's way is the deck");
            Assert.That(command.JoinedToDecks, Is.EqualTo(1), "the approach");
            Assert.That(command.CarriedWays, Has.Member(10L), "the bridge's way, counted for the import's progress");
            Assert.That(command.JoinedWays, Has.Member(11L));
            Assert.That(command.CutWays, Is.Empty);
            Assert.That(SegmentsAt(north.Node), Is.EqualTo(2), "joined to the deck's end, at its height");
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>())) Assert.That(q.CalculateEntityCount(), Is.EqualTo(deckSegments));

            // Nothing imported runs along the deck: the only road at its middle is the deck.
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.Exclude<LandmarkDeck>()))
            using (NativeArray<Entity> imported = q.ToEntityArray(Allocator.Temp))
            {
                Assert.That(imported.Length, Is.GreaterThan(0));
                foreach (Entity e in imported)
                {
                    Bezier3 c = Em.GetComponentData<RoadSegment>(e).Curve;
                    Assert.That(math.max(c.A.z, c.D.z), Is.LessThanOrEqualTo(-299f), "the approach lies north of the deck");
                }
            }
        }
    }
}
