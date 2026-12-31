using System.Numerics;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Earthworks in a city (issue #1808, <see cref="StandingOnGround"/>): the
    /// brush, the slope tool, walls and canals are refused with the reason under
    /// a building and over a metro, and take a road and its poles along.
    /// </summary>
    public class StandingOnGroundTests
    {
        const float Ground = 10f;
        const string Source = "test metro";
        World m_World;
        TerrainMap m_Map;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(Ground));
            MapSession.Open(m_Map, "Standing on ground");
            m_World = new World("Standing on ground test");
            m_World.CreateSystem<SimClockSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            UndergroundIndex.Unregister(Source);
            m_World.Dispose();
            RoadEngineering.Reset();
            MapSession.Close();
        }

        void House(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            PersistentIds.Assign(Em, e);
            var lot = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(6f, 6f));
            Em.SetComponentData(e, new Building { Plot = lot, Footprint = lot, GroundLevel = Ground, Floors = 2 });
        }

        /// <summary>A tube along z = 0 whose roof lies <paramref name="depthM"/> under the ground.</summary>
        static void Metro(float depthM) => UndergroundIndex.Register(Source, (em, into) => into.Add(new UndergroundVolume(
            new UndergroundOwner(UndergroundKind.Tunnel, 1), new Vector3(-500f, Ground - depthM - 3f, 0f), new Vector3(500f, Ground - depthM - 3f, 0f), 3f, 3f)));

        Entity Road()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150f, Ground, 0f), new float3(150f, Ground, 0f)));
            return RoadNetworkEditor.FindSegment(Em, new float3(0f, Ground, 0f), 5f, out _);
        }

        TerraformCommand Brush(float x, float z, float metres, float radius = 64f, TerraformContext context = TerraformContext.ScenarioEditor)
        {
            var c = new TerraformCommand(new TerraformBrush
            {
                Centre = new float2(x, z), Radius = radius, Strength = math.abs(metres), Operation = metres < 0f ? TerraformOperation.Lower : TerraformOperation.Raise,
            }, context);
            c.Apply(Em, 1);
            return c;
        }

        float At(float x, float z) => m_Map.HeightAt(new float2(x, z));

        static float2[] Line(float x0, float z0, float x1, float z1) => new[] { new float2(x0, z0), new float2(x1, z1) };

        [Test]
        public void NothingDigsUnderAHouse()
        {
            House(0f, 0f);
            TerraformCommand brush = Brush(20f, 0f, -2f);
            Assert.That(brush.Reason, Is.Not.Null);
            Assert.That(brush.Result.Applied, Is.False);
            Assert.That(At(20f, 0f), Is.EqualTo(Ground), "nothing moved, not beside it either");
            Assert.That(Brush(200f, 0f, -2f).Reason, Is.Null);

            var slope = new TerraformSlopeCommand(new float2(-100f, 0f), new float2(210f, 0f), 16f, TerraformContext.ScenarioEditor);
            slope.Apply(Em, 1);
            Assert.That(slope.Reason, Is.EqualTo(brush.Reason));

            var canal = new DigCanalCommand(Line(0f, -100f, 0f, 100f), new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage, true);
            canal.Apply(Em, 1);
            Assert.That(canal.Built, Is.EqualTo(0));
            Assert.That(canal.Reason, Is.EqualTo(brush.Reason));

            var wall = new BuildWallCommand(WallKind.FloodWall, Line(0f, -100f, 0f, 100f), Ground + 2f, float.NaN, null, true, float.NaN, true);
            wall.Apply(Em, 1);
            Assert.That(wall.Built, Is.EqualTo(0));
            Assert.That(wall.Reason, Is.EqualTo(brush.Reason));
        }

        [Test]
        public void AMetroKeepsItsCoverInTheEditorToo()
        {
            Metro(depthM: 5f);
            Assert.That(Brush(0f, 0f, -2f).Reason, Is.Null, "3 m left");
            Assert.That(Brush(0f, 0f, -2f).Reason, Is.Not.Null, "1 m would be");
            Assert.That(At(0f, 0f), Is.EqualTo(Ground - 2f).Within(1e-3f));
            Assert.That(Brush(0f, 0f, 2f).Reason, Is.Null, "filling it again");

            var canal = new DigCanalCommand(Line(200f, -100f, 200f, 100f), new[] { 10f }, new[] { 6f }, CanalBank.Earth, CanalUse.Drainage, true);
            canal.Apply(Em, 1);
            Assert.That(canal.Built, Is.EqualTo(0));
            Assert.That(canal.Reason, Is.Not.Null);
        }

        [Test]
        public void ACellarStopsADigBesideItsHouse()
        {
            UndergroundIndex.Register(Source, (em, into) => into.Add(
                UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, 1), 0f, 0f, System.Numerics.Vector2.UnitY, 20f, 20f, Ground - 0.5f, Ground - 4f)));
            Assert.That(Brush(0f, 0f, -0.2f).Reason, Is.Not.Null);
        }

        [Test]
        public void ARoadRisesWithItsGroundUpToItsSteepestSlope()
        {
            Entity road = Road();
            RoadSegment before = Em.GetComponentData<RoadSegment>(road);
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(-150f, Ground, 12f), Kind = UtilityKind.Power, Rating = 100 });

            Assert.That(Brush(-150f, 0f, 1f, 200f).Reason, Is.Null);
            RoadSegment after = Em.GetComponentData<RoadSegment>(road);
            Assert.That(after.Curve.A.y, Is.EqualTo(before.Curve.A.y + 1f).Within(0.02f), "its end went up with the ground");
            Assert.That(Em.GetComponentData<RoadNode>(after.Start).Position.y, Is.EqualTo(after.Curve.A.y).Within(1e-3f));
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(Ground + 1f).Within(0.02f));

            TerraformCommand steep = Brush(0f, 0f, -10f, 32f);
            Assert.That(steep.Reason, Is.EqualTo(GroundStanding.TooSteep));
        }

        [Test]
        public void ACanalAcrossARoadAsksForABridge()
        {
            Road();
            var canal = new DigCanalCommand(Line(0f, -100f, 0f, 100f), new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage, true);
            canal.Apply(Em, 1);
            Assert.That(canal.Built, Is.EqualTo(0));
            Assert.That(canal.Reason, Is.EqualTo(GroundStanding.BridgeFirst));

            var wall = new BuildWallCommand(WallKind.FloodWall, Line(40f, -100f, 40f, 100f), Ground + 2f, float.NaN, null, true, float.NaN, true);
            wall.Apply(Em, 1);
            Assert.That(wall.Reason, Is.Null, "a flood wall crosses it, with a gate");
        }

        BuildWallCommand Wall(WallKind kind, float2[] line, float top, bool highSideLeft = true)
        {
            var c = new BuildWallCommand(kind, line, top, float.NaN, null, highSideLeft, float.NaN, true);
            c.Apply(Em, 1);
            return c;
        }

        DigCanalCommand Dig(float2[] line, StoodBefore before = null)
        {
            var c = new DigCanalCommand(line, new[] { 10f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage, true) { Before = before };
            c.Apply(Em, 1);
            return c;
        }

        [Test]
        public void ALeveeDoesNotBuryAStreetNorAHouseAtItsFoot()
        {
            Road();
            BuildWallCommand levee = Wall(WallKind.Levee, Line(0f, -100f, 0f, 100f), Ground + 3f);
            Assert.That(levee.Reason, Is.Not.Null);
            Assert.That(levee.Built, Is.EqualTo(0));
            Assert.That(At(0f, 0f), Is.EqualTo(Ground).Within(0.05f));

            House(410f, 0f); // 4 m past the crest's edge: under its slope
            Assert.That(Wall(WallKind.Levee, Line(400f, -100f, 400f, 100f), Ground + 3f).Reason, Is.Not.Null);
            Assert.That(Wall(WallKind.Levee, Line(300f, -100f, 300f, 100f), Ground + 3f).Reason, Is.Null, "where nothing stands");
        }

        [Test]
        public void ATerracesWallStaysWhileAHouseStandsOnIt()
        {
            BuildWallCommand wall = Wall(WallKind.Retaining, Line(0f, -60f, 0f, 60f), Ground + 3f);
            Assert.That(wall.Reason, Is.Null);
            Assert.That(At(-10f, 0f), Is.EqualTo(Ground + 3f).Within(0.05f), "the terrace");
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(-10f, Ground + 3f, 30f), Kind = UtilityKind.Power, Rating = 100 });
            House(-10f, 0f);

            var remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 2);
            Assert.That(remove.Removed, Is.False);
            Assert.That(remove.Reason, Is.EqualTo(Brush(-10f, 0f, -1f).Reason));
            Assert.That(At(-10f, 0f), Is.EqualTo(Ground + 3f).Within(0.05f));

            using (EntityQuery houses = Em.CreateEntityQuery(typeof(Building))) Em.DestroyEntity(houses);
            remove = new RemoveWallCommand(wall.Built);
            remove.Apply(Em, 3);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(At(-10f, 0f), Is.EqualTo(Ground).Within(0.05f));
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(Ground).Within(0.05f), "its pole goes down with it");
        }

        [Test]
        public void AQuayAtACanalsEdgeCanBeTakenAwayAndLeavesTheCanalAsItWas()
        {
            Waterworks works = WaterworksSession.Current;
            var ground = WaterworksSession.Ground(m_Map);
            CanalPlan channel = Waterworks.PlanCanal(ground, null, new[] { 0f, 0f }, new[] { -300f, 300f }, new[] { 40f }, new[] { 3f }, CanalBank.Earth, CanalUse.Navigation);
            Assert.That(channel.Reason, Is.Null);
            WaterCanal canal = works.BuildCanal(channel, ground, 0, false);
            float level = canal.Pounds[0].Level;
            float[] Bed()
            {
                var bed = new float[13 * 41];
                for (int k = 0; k < bed.Length; k++) bed[k] = At(-24f + 4f * (k % 13), -100f + 5f * (k / 13));
                return bed;
            }

            float[] before = Bed();
            WallPlan plan = Waterworks.PlanWall(ground, null, WallKind.Quay, null, new[] { 20f, 20f }, new[] { -80f, 80f }, float.NaN, 5f,
                waterAt: (i, j) => math.abs(ground.MinX + i * 8f) <= 20f && math.abs(ground.MinZ + j * 8f) <= 300f ? level : float.NaN);
            Assert.That(plan.Reason, Is.Null);
            Assert.That(StandingOnGround.Wall(Em, m_Map, plan).Verdict.Reason, Is.Null, "a quay is built at a canal's edge");
            WaterWall quay = works.BuildWall(plan, ground, 0, false);
            Assert.That(Bed(), Is.Not.EqualTo(before), "its berth is dredged");

            var remove = new RemoveWallCommand(quay.Id);
            remove.Apply(Em, 2);
            Assert.That(remove.Reason, Is.Null);
            Assert.That(remove.Removed, Is.True);
            Assert.That(Bed(), Is.EqualTo(before).Within(0.01f), "the canal's bed is as it was");
        }

        [Test]
        public void TheBuildingsArePutTogetherOnceForAllTheWallsOfTheirPads()
        {
            House(0f, 0f);
            ulong house;
            using (EntityQuery houses = Em.CreateEntityQuery(typeof(Building))) house = PersistentIds.Of(Em, houses.GetSingletonEntity());
            System.Collections.Generic.HashSet<ulong> standing = null;
            Assert.That(PadWallSystem.Held(Em, new WaterWall { BuildingId = 0 }, ref standing), Is.True, "not looked up yet");
            Assert.That(standing, Is.Null, "and nothing asked for it");
            Assert.That(PadWallSystem.Held(Em, new WaterWall { BuildingId = house }, ref standing), Is.True);
            System.Collections.Generic.HashSet<ulong> first = standing;
            Assert.That(PadWallSystem.Held(Em, new WaterWall { BuildingId = house + 1 }, ref standing), Is.False, "its building is gone");
            Assert.That(standing, Is.SameAs(first));
        }

        [Test]
        public void AnUndoneCanalComesBackUnlessARoadWasBuiltSince()
        {
            int id = Dig(Line(0f, -100f, 0f, 100f)).Built;
            Assert.That(id, Is.GreaterThan(0));
            var remove = new RemoveCanalCommand(id);
            remove.Apply(Em, 2);
            Assert.That(remove.Removed, Is.True);

            Road();
            DigCanalCommand since = Dig(Line(0f, -100f, 0f, 100f), StoodBefore.Read(remove.Stood));
            Assert.That(since.Built, Is.EqualTo(0));
            Assert.That(since.Reason, Is.EqualTo(GroundStanding.BridgeFirst));

            // The same road, had it been there already.
            StoodBefore before = StoodBefore.Read(StoodBefore.Now(Em, WaterworksSession.Current, id).Write());
            Assert.That(Dig(Line(0f, -100f, 0f, 100f), before).Built, Is.EqualTo(id));
        }

        [Test]
        public void NewWorksSpareTheStandingOnesButMayJoinThem()
        {
            Assert.That(Wall(WallKind.Retaining, Line(0f, -60f, 0f, 60f), Ground + 3f).Reason, Is.Null);
            Assert.That(Dig(Line(-100f, 0f, 100f, 0f)).Built, Is.EqualTo(0), "not through it");
            Assert.That(Wall(WallKind.Levee, Line(4f, -60f, 4f, 60f), Ground + 3f).Built, Is.EqualTo(0), "nor along its foot");
            Assert.That(Wall(WallKind.Retaining, Line(0f, 60f, 0f, 160f), Ground + 3f).Reason, Is.Null, "end to end");
        }

        [Test]
        public void TheGroundBesideARoadOfEvenGradeKeepsItsHouseAndItsPole()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150f, Ground, 0f), new float3(150f, Ground, 0f)), RoadNetworkEditor.DefaultCrossSection(),
                RoadVerticalMode.ConstantSlopeGraded, TerraformContext.ScenarioEditor, out _, out _);
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(-40f, At(-40f, 14f), 14f), Kind = UtilityKind.Power, Rating = 100 });
            House(40f, 20f);
            float house = At(40f, 15f);

            Assert.That(Brush(-150f, 0f, -1f).Reason, Is.Null);
            Assert.That(At(40f, 15f), Is.EqualTo(house).Within(1e-3f), "no ground moves under a house, away from the brush either");
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(At(-40f, 14f)).Within(0.05f), "its pole stands on the ground");
        }

        [Test]
        public void AWallOnASharedEdgeIsThePlotsOnItsRight()
        {
            var left = new Rect2(new float2(-10f, 0f), new float2(0f, 1f), new float2(10f, 15f));
            var right = new Rect2(new float2(10f, 0f), new float2(0f, 1f), new float2(10f, 15f));
            float2 south = new float2(0f, -15f), north = new float2(0f, 15f);
            Assert.That(PadWallSystem.AlongEdge(right, south, north), Is.True);
            Assert.That(PadWallSystem.AlongEdge(left, south, north), Is.False);
            Assert.That(PadWallSystem.AlongEdge(left, north, south), Is.True);
            Assert.That(PadWallSystem.AlongEdge(right, north, south), Is.False);
        }

        [Test]
        public void WhatIsAskedBeforehandIsWhatTheBrushThenMoves()
        {
            foreach (TerraformOperation op in new[] { TerraformOperation.Raise, TerraformOperation.Flatten, TerraformOperation.Smooth, TerraformOperation.Restore })
            foreach (int spacing in new[] { 0, TerrainDetail.OneMetre })
            {
                Brush(300f, 300f, 3f, 40f); // something to flatten, smooth and restore
                var brush = new TerraformBrush { Centre = new float2(310f, 300f), Radius = 30f, Strength = 0.5f, Operation = op, TargetHeight = 4f, DetailSpacing = spacing };
                MovedGround moved = GroundMoves.Of(m_Map, brush);
                float[] before = Heights();
                Terraformer.Apply(m_Map, brush, TerraformContext.ScenarioEditor);
                float[] after = Heights();
                for (int k = 0; k < before.Length; k++)
                {
                    Assert.That(moved.At(312f, HeightZ(k)), Is.EqualTo(after[k] - before[k]).Within(0.05f), $"{op} at {spacing}, point {k}");
                }
            }
        }

        // Between the map's own samples too (they lie every 8 m from the corner at -1024), and past the brush's rim.
        static float HeightZ(int k) => 262f + 2.5f * k;

        float[] Heights()
        {
            var h = new float[32];
            for (int k = 0; k < h.Length; k++) h[k] = At(312f, HeightZ(k));
            return h;
        }
    }
}
