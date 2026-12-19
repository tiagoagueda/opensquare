using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Landmark structures carrying their networks by themselves (issue #591):
    /// placing an asset's [deck-*] puts a road and a railway into the network
    /// at their level, with [structure]'s limits, joined to what is built up to
    /// their ends of their own network and level; removing the asset removes them.
    /// </summary>
    public class LandmarkDeckRoadTests
    {
        const string Head = @"id = ""bridge""
name = ""A bridge""
type = ""landmark""
model = ""model.glb""
width_m = 30.0
depth_m = 600.0
height_m = 40.0

[structure]
road_speed_kmh = 70
road_advisory_speed_kmh = 40
rail_speed_kmh = 60
";

        // A road deck 30 m up from z = -300 to z = 300 over a 3 m crest, and a railway 8 m under it to z = 270.
        const string Decks = @"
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

        // Its approach: from the bridge's north end on to the north, at the same levels.
        const string Approach = @"
[deck-road]
network = ""road""
preset = ""core.motorway""
lanes = [3, 3]
line = [[0.0, 30.0, -300.0], [0.0, 25.0, -500.0]]

[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
electrification = ""overhead""
gauge_mm = 1668
line = [[0.0, 22.0, -300.0], [0.0, 18.0, -480.0]]
";

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Landmark Deck Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f)), "Flat");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        List<(Entity Segment, LandmarkDeck Owner)> Decks0()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            var list = new List<(Entity, LandmarkDeck)>();
            foreach (Entity e in entities) list.Add((e, Em.GetComponentData<LandmarkDeck>(e)));
            return list;
        }

        int Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            return q.CalculateEntityCount();
        }

        [Test]
        public void PlacingTheAssetPutsARoadAndARailwayIntoTheNetworkAtTheirLevel()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            Assert.That(RoadNetworkEditor.BuildLandmarkDecks(Em, 7, bridge, new float2(100f, 0f), 0f, 0f), Is.EqualTo(3), "two pieces of road, one of railway");
            List<(Entity Segment, LandmarkDeck Owner)> decks = Decks0();
            Assert.That(decks.Count, Is.EqualTo(3));
            int roads = 0, rails = 0;
            foreach ((Entity segment, LandmarkDeck owner) in decks)
            {
                Assert.That(owner.AssetId, Is.EqualTo(7));
                RoadSegment data = Em.GetComponentData<RoadSegment>(segment);
                CrossSection section = SegmentCrossSection.Read(Em, segment);
                Assert.That(data.Vertical, Is.EqualTo(RoadVerticalMode.ConstantSlopeElevated));
                if (section.Network == TrackNetwork.Road)
                {
                    roads++;
                    Assert.That(owner.Deck, Is.EqualTo(0));
                    Assert.That(section.SpeedLimit * 3.6f, Is.EqualTo(70f).Within(0.01f), "[structure]'s road limit");
                    Assert.That(owner.AdvisorySpeed * 3.6f, Is.EqualTo(40f).Within(0.01f), "and its advisory speed");
                    Assert.That(section.Count(LaneType.Driving, LaneDirection.Forward), Is.EqualTo(3));
                    Assert.That(section.Count(LaneType.Driving, LaneDirection.Backward), Is.EqualTo(3));
                    Assert.That(section.Modules.Count, Is.EqualTo(1), "the water main along it");
                    Assert.That(math.max(data.Curve.A.y, data.Curve.D.y), Is.EqualTo(33f).Within(0.01f), "the crest, in the air");
                    Assert.That(data.Curve.Position(0.5f).y, Is.GreaterThan(30.5f), "not graded to an even slope");
                }
                else
                {
                    rails++;
                    Assert.That(section.Network, Is.EqualTo(TrackNetwork.Rail));
                    Assert.That(section.TrackGaugeMm, Is.EqualTo(1668), "Iberian gauge");
                    Assert.That((section.Overhead & OverheadWires.RailCatenary) != 0, Is.True, "under wire");
                    Assert.That(section.SpeedLimit * 3.6f, Is.EqualTo(60f).Within(0.01f), "[structure]'s rail limit");
                    Assert.That(data.Curve.A.y, Is.EqualTo(22f).Within(0.01f));
                }
            }

            Assert.That((roads, rails), Is.EqualTo((2, 1)));
            // The model's x mirrored, its z along the heading: the deck runs north-south through x = 100.
            RoadSegment any = Em.GetComponentData<RoadSegment>(decks[0].Segment);
            Assert.That(any.Curve.A.x, Is.EqualTo(100f).Within(0.01f));

            // Its road lanes keep to the advisory speed as on a tight curve; its tracks to their limit.
            LaneNetworkSingleton lanes = LaneNetworkSystem.Rebuild(Em);
            bool sawRoad = false;
            foreach (NetLane lane in lanes.Network.Lanes)
            {
                if (lane.Type != LaneType.Driving) continue;
                sawRoad = true;
                Assert.That(lane.CurveSpeed * 3.6f, Is.LessThanOrEqualTo(40.01f));
            }

            Assert.That(sawRoad, Is.True, "the deck's lanes are in the lane network");
        }

        [Test]
        public void ItsEndsJoinWhatIsThereOfTheirOwnNetworkAndLevel()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            AssetDefinition approach = AssetDefinition.Parse(Head.Replace("\"bridge\"", "\"approach\"") + Approach);

            // A street on the ground under the bridge's north end: 30 m below, it does not join.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-100, 0, -300), new float3(0, 0, -300))), Is.EqualTo(1));
            RoadNetworkEditor.BuildLandmarkDecks(Em, 1, bridge, float2.zero, 0f, 0f);
            Entity street = Entity.Null;
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.Exclude<LandmarkDeck>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                Assert.That(found.Length, Is.EqualTo(1));
                street = found[0];
            }

            Entity streetEnd = Em.GetComponentData<RoadSegment>(street).End;
            Assert.That(Em.GetBuffer<NodeSegment>(streetEnd).Length, Is.EqualTo(1), "the street's end stays its own");

            // The approach placed after it: its road joins the bridge's road, its railway the bridge's railway.
            RoadNetworkEditor.BuildLandmarkDecks(Em, 2, approach, float2.zero, 0f, 0f);
            Entity roadJoint = RoadNetworkEditor.FindNode(Em, new float3(0, 30, -300), 0.5f);
            int atRoad = 0, atRail = 0;
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>()))
            using (NativeArray<Entity> nodes = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity node in nodes)
                {
                    float3 p = Em.GetComponentData<RoadNode>(node).Position;
                    if (math.distance(p.xz, new float2(0, -300)) > 0.5f) continue;
                    int n = Em.GetBuffer<NodeSegment>(node).Length;
                    if (math.abs(p.y - 30f) < 0.01f) atRoad = n;
                    if (math.abs(p.y - 22f) < 0.01f) atRail = n;
                }
            }

            Assert.That(roadJoint, Is.Not.EqualTo(Entity.Null));
            Assert.That(atRoad, Is.EqualTo(2), "one road through the joint");
            Assert.That(atRail, Is.EqualTo(2), "one railway through the joint, not joined to the road above it");

            // Removing the bridge takes its decks; the approach and the street stay, and the joint with them.
            int before = Segments();
            Assert.That(RoadNetworkEditor.RemoveLandmarkDecks(Em, new HashSet<int> { 1 }), Is.EqualTo(3));
            Assert.That(Segments(), Is.EqualTo(before - 3));
            Assert.That(Decks0().Count, Is.EqualTo(2), "the approach's road and railway");
            foreach ((Entity segment, LandmarkDeck owner) in Decks0())
            {
                Assert.That(owner.AssetId, Is.EqualTo(2));
                RoadSegment data = Em.GetComponentData<RoadSegment>(segment);
                Assert.That(Em.Exists(data.Start) && Em.Exists(data.End), Is.True, "the joint stays with the approach");
            }

            Assert.That(Em.Exists(street), Is.True);
        }

        [Test]
        public void TheBulldozerLeavesADeckAndARoadUnderItDoesNotJoinItsMiddle()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            RoadNetworkEditor.BuildLandmarkDecks(Em, 3, bridge, float2.zero, 0f, 0f);
            int decks = Decks0().Count;

            var bulldoze = new OpenSquare.Commands.BulldozeRoadCommand(new float3(0f, 0f, -150f));
            bulldoze.Apply(Em, 0);
            Assert.That(bulldoze.Removed, Is.False, "part of the landmark: remove the landmark");
            Assert.That(bulldoze.RefusedLandmark, Is.Not.Null);
            Assert.That(Decks0().Count, Is.EqualTo(decks));

            // A street on the ground ending under the deck's crest (its middle node, 33 m up) keeps its own end.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-80, 0, 2), new float3(0, 0, 2))), Is.EqualTo(1));
            Entity crest = Entity.Null;
            using (EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>()))
            using (NativeArray<Entity> nodes = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity node in nodes)
                {
                    if (math.abs(Em.GetComponentData<RoadNode>(node).Position.y - 33f) < 0.01f) crest = node;
                }
            }

            Assert.That(crest, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetBuffer<NodeSegment>(crest).Length, Is.EqualTo(2), "only the deck's two pieces meet up there");
            Assert.That(Decks0().Count, Is.EqualTo(decks), "nor was the deck split for it");
        }

        [Test]
        public void AnAvenueWithTramKeepsItsTracksBetweenTheCarriagewaysOnADeck()
        {
            // The Erasmusbrug's deck: two lanes each way, 3.3 m, with the trams' own two tracks down the middle.
            AssetDefinition a = AssetDefinition.Parse(Head + @"
[deck-road]
network = ""road""
preset = ""core.tram-avenue""
lanes = [2, 2]
lane_width_m = 3.3
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]
");
            StructureDeck deck = a.Decks.Single();
            CrossSection section = RoadNetworkEditor.LandmarkDeckSection(a, deck, Core.Setup.TrafficSides.Default);
            Assert.That(section, Is.Not.Null);
            Assert.That(section.Network, Is.EqualTo(TrackNetwork.Road), "a road trams share, as on any street");
            Assert.That(section.Lanes.Count(l => l.Type == LaneType.Driving), Is.EqualTo(4));
            Assert.That(section.Lanes.Where(l => l.Type == LaneType.Driving).All(l => l.Width == 3.3f), Is.True);
            Assert.That(section.Lanes.Count(l => l.Type == LaneType.LightRail), Is.EqualTo(2));
            Assert.That(section.Overhead & OverheadWires.TramCatenary, Is.EqualTo(OverheadWires.TramCatenary));
            // The tracks lie between the two directions' driving lanes.
            int firstTrack = section.Lanes.FindIndex(l => l.Type == LaneType.LightRail);
            int lastBackward = section.Lanes.FindLastIndex(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward);
            int firstForward = section.Lanes.FindIndex(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward);
            Assert.That(firstTrack, Is.GreaterThan(lastBackward));
            Assert.That(firstTrack + 1, Is.LessThan(firstForward));
            Assert.That(section.TrackGaugeMm, Is.EqualTo(1435), "standard gauge");
            Assert.That(StructureSpec.SpeedOf(a.Structure, deck), Is.EqualTo(70));
        }

        [Test]
        public void ADeckSignsItsLanesByKind()
        {
            // The Erasmusbrug's trams at 60 on a 70 road here (its own is 50), and Long Bien's lanes for motorcycles and bicycles (#923, #926).
            AssetDefinition a = AssetDefinition.Parse(Head + @"
[deck-road]
network = ""road""
preset = ""core.tram-avenue""
lanes = [2, 2]
lane_speed_kmh = [""light-rail 60""]
lane_users = [""driving motorcycle+bike""]
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]
");
            StructureDeck deck = a.Decks.Single();
            CrossSection section = RoadNetworkEditor.LandmarkDeckSection(a, deck, Core.Setup.TrafficSides.Default);
            Assert.That(section, Is.Not.Null);
            Assert.That(section.SpeedLimit, Is.EqualTo(70f / 3.6f).Within(1e-4f), "the deck's limit");
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                if (lane.Type == LaneType.LightRail) Assert.That(section.LaneSpeedLimit(i), Is.EqualTo(60f / 3.6f).Within(1e-4f));
                if (lane.Type == LaneType.Driving)
                {
                    Assert.That(section.LaneSpeedLimit(i), Is.EqualTo(section.SpeedLimit), "the road's lanes keep the deck's");
                    Assert.That(lane.Vehicles, Is.EqualTo(LaneVehicles.Motorcycle | LaneVehicles.Bike));
                }
            }

            Assert.That(RoadPresets.Get("core.tram-avenue").HasLaneRules, Is.False, "the preset itself is untouched");

            // Written back as read (the asset editor).
            var w = new Core.Modding.TomlWriter();
            deck.Write(w);
            Assert.That(w.ToString(), Does.Contain("lane_speed_kmh = [\"light-rail 60\"]"));
            Assert.That(w.ToString(), Does.Contain("lane_users = [\"driving motorcycle+bike\"]"));

            Assert.Throws<Core.Modding.ModException>(() => AssetDefinition.Parse(Head + @"
[deck-road]
network = ""road""
preset = ""core.avenue""
lane_speed_kmh = [""sidewalk 20""]
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]
"), "a footway takes no limit");
            Assert.Throws<Core.Modding.ModException>(() => AssetDefinition.Parse(Head + @"
[deck-track]
network = ""rail""
lane_users = [""driving motorcycle""]
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]
"), "a rail deck has no road lanes");
        }

        [Test]
        public void ASharedPathIsAPathDeckForPeopleWalkingAndCycling()
        {
            AssetDefinition a = AssetDefinition.Parse(Head + @"
[deck-path-spine]
network = ""path""
preset = ""core.shared-path""
line = [[0.0, 13.6, -100.0], [0.0, 13.6, 90.0]]
");
            CrossSection section = RoadNetworkEditor.LandmarkDeckSection(a, a.Decks.Single(), Core.Setup.TrafficSides.Default);
            Assert.That(section, Is.Not.Null, "a path deck takes a path with cycle lanes, as it has no driving or bus lane");
            Assert.That(section.Has(LaneType.Sidewalk) && section.Has(LaneType.Biking), Is.True);
        }

        [Test]
        public void TramTrackAndAPipeBridgeGoIntoTheirNetworks()
        {
            AssetDefinition a = AssetDefinition.Parse(Head + @"
[deck-tram]
network = ""road""
preset = ""core.tram-track""
line = [[0.0, 20.0, -100.0], [0.0, 20.0, 100.0]]

[deck-water]
network = ""utility""
utilities = [""water:300""]
line = [[-6.0, 18.0, -100.0], [-6.0, 18.0, 0.0], [-6.0, 18.0, 100.0]]
");
            Assert.That(RoadNetworkEditor.BuildLandmarkDecks(Em, 9, a, float2.zero, 0f, 0f), Is.EqualTo(1 + 2));
            List<(Entity Segment, LandmarkDeck Owner)> decks = Decks0();
            Assert.That(decks.Count, Is.EqualTo(1));
            Assert.That(SegmentCrossSection.Read(Em, decks[0].Segment).Network, Is.EqualTo(TrackNetwork.Tram));

            using (EntityQuery runs = Em.CreateEntityQuery(ComponentType.ReadOnly<Core.Utilities.UtilityLine>(), ComponentType.ReadOnly<LandmarkUtilityRun>()))
            {
                Assert.That(runs.CalculateEntityCount(), Is.EqualTo(2), "the main in two lines, through a joint");
            }

            Assert.That(RoadNetworkEditor.RemoveLandmarkDecks(Em, new HashSet<int> { 9 }), Is.EqualTo(3));
            using EntityQuery lines = Em.CreateEntityQuery(ComponentType.ReadOnly<Core.Utilities.UtilityLine>());
            Assert.That(lines.CalculateEntityCount(), Is.EqualTo(0));
            using EntityQuery points = Em.CreateEntityQuery(ComponentType.ReadOnly<Core.Utilities.UtilityPoint>());
            Assert.That(points.CalculateEntityCount(), Is.EqualTo(0), "nor its joints");
        }

        [Test]
        public void AMovedAssetKeepsItsIdAndHeading()
        {
            int id = PlacedAssets.Place(Em, 77u, new float2(10f, 10f), 0f);
            Assert.That(PlacedAssets.Move(Em, id, new float2(40.004f, 12f), 90.004f, out PlacedAsset moved), Is.True);
            Assert.That(moved.Id, Is.EqualTo(id));
            Assert.That(moved.Position.x, Is.EqualTo(40f).Within(1e-4f), "to the centimetre");
            Assert.That(moved.Yaw, Is.EqualTo(90f).Within(1e-4f), "to a hundredth of a degree");
            Assert.That(PlacedAssets.Move(Em, id + 100, float2.zero, 0f, out _), Is.False);
        }

        [Test]
        public void RemovingThePlacedAssetRemovesItsDecks()
        {
            AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
            int id = PlacedAssets.Place(Em, 1234u, new float2(50f, 0f), 0f);
            RoadNetworkEditor.BuildLandmarkDecks(Em, id, bridge, new float2(50f, 0f), 0f, 0f);
            Assert.That(Decks0().Count, Is.EqualTo(3));
            Assert.That(PlacedAssets.RemoveNear(Em, new float2(50f, 0f), 5f), Is.EqualTo(1));
            Assert.That(Decks0(), Is.Empty);
            Assert.That(Segments(), Is.EqualTo(0), "nothing of them is left");
            using EntityQuery nodes = Em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>());
            Assert.That(nodes.CalculateEntityCount(), Is.EqualTo(0), "nor their nodes");
        }

        [Test]
        public void ATownCannotRemoveALandmarkWhoseDeckCarriesTheStatesMain()
        {
            // #818, tested in #828: the deck's water main is the state's, and goes with the deck.
            Core.Utilities.UtilityRules old = Core.Utilities.UtilityRules.Current;
            Core.Utilities.UtilityRules.Current = Core.Utilities.UtilityRules.FromOwners((network, part) => Core.Utilities.UtilityOwner.State);
            try
            {
                AssetDefinition bridge = AssetDefinition.Parse(Head + Decks);
                int id = PlacedAssets.Place(Em, 1234u, new float2(50f, 0f), 0f);
                RoadNetworkEditor.BuildLandmarkDecks(Em, id, bridge, new float2(50f, 0f), 0f, 0f);
                Assert.That(Decks0().Count, Is.EqualTo(3));

                var town = new RemovePlacedAssetsCommand(new float2(50f, 0f), 5f);
                town.Apply(Em, 0);
                Assert.That(town.Removed, Is.EqualTo(0));
                Assert.That(town.Reason, Does.Contain("national"));
                Assert.That(Decks0().Count, Is.EqualTo(3), "the decks stay");
                Assert.That(AreaBulldoze.StateRefusal(Em, town), Is.EqualTo(town.Reason), "area bulldoze leaves it out first");

                var clear = new ClearPlacedAssetsCommand();
                clear.Apply(Em, 0);
                Assert.That(clear.Removed, Is.EqualTo(0));
                Assert.That(clear.Reason, Does.Contain("national"));

                var state = new RemovePlacedAssetsCommand(new float2(50f, 0f), 5f) { AsState = true };
                Assert.That(CommandPermissions.AllFor(state, Em), Has.Member(Core.Politics.Permissions.StateGrid), "the flag alone is not trusted");
                Assert.That(AreaBulldoze.StateRefusal(Em, state), Is.Null);
                state.Apply(Em, 0);
                Assert.That(state.Removed, Is.EqualTo(1));
                Assert.That(Decks0(), Is.Empty);
            }
            finally
            {
                Core.Utilities.UtilityRules.Current = old;
            }
        }
    }
}
