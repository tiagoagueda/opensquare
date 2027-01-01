using NUnit.Framework;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Ground that moves in the world (issues #838, #839, <see cref="GroundSettling"/>):
    /// a deposit under a building, a solar farm, a road and a pole leaves none
    /// of them off the ground; one that moves too far wrecks them; a meteor's
    /// bowl removes everything in it; utility facilities are damage targets.
    /// </summary>
    public class GroundSettlingTests
    {
        const float Ground = 10f;
        World m_World;
        TerrainMap m_Map;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(Ground));
            MapSession.Open(m_Map, "Ground that moves");
            DisasterDamage.Reset();
            m_World = new World("Ground settling test");
            m_World.CreateSystem<SimClockSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            DisasterDamage.Reset();
            RoadEngineering.Reset();
            MapSession.Close();
        }

        Entity House(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new Building
            {
                Plot = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(6f, 6f)),
                Footprint = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(5f, 5f)),
                GroundLevel = Ground,
                Floors = 2,
                GroundFloorHeight = 3f,
                UpperFloorHeight = 3f,
                HousingArea = 160f,
                Homes = 2,
                BuiltYear = 2000,
            });
            return e;
        }

        Entity SolarFarm(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(UtilityFacility), typeof(SolarSite));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new UtilityFacility { Type = new FixedString64Bytes("test.solar"), Position = new float3(x, Ground, z) });
            Em.SetComponentData(e, new SolarSite { Panels = 100, BuiltCents = 50_000_000 });
            DynamicBuffer<SolarSiteCorner> corners = Em.AddBuffer<SolarSiteCorner>(e);
            corners.Add(new SolarSiteCorner { Xz = new float2(x - 40f, z - 40f) });
            corners.Add(new SolarSiteCorner { Xz = new float2(x + 40f, z - 40f) });
            corners.Add(new SolarSiteCorner { Xz = new float2(x + 40f, z + 40f) });
            corners.Add(new SolarSiteCorner { Xz = new float2(x - 40f, z + 40f) });
            return e;
        }

        Entity Pole(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new UtilityPoint { Position = new float3(x, Ground, z), Kind = UtilityKind.Power, Rating = 100 });
            return e;
        }

        Entity Line(Entity a, Entity b)
        {
            Entity e = Em.CreateEntity(typeof(UtilityLine));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new UtilityLine { A = a, B = b, Type = new FixedString64Bytes("test.line"), Length = 50f });
            return e;
        }

        Entity Road(float z)
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150f, Ground, z), new float3(150f, Ground, z)));
            return RoadNetworkEditor.FindSegment(Em, new float3(0f, Ground, z), 5f, out _);
        }

        /// <summary>Moves the ground by <paramref name="metres"/> over a square round the origin, and hands back the change.</summary>
        GroundChange Deposit(float halfSide, float metres)
        {
            Terraformer.Deposit(m_Map, new float4(-halfSide, -halfSide, halfSide, halfSide), _ => metres, out GroundChange moved);
            Assert.That(moved, Is.Not.Null);
            return moved;
        }

        float GroundAt(float x, float z) => m_Map.HeightAt(new float2(x, z));

        [Test]
        public void ADepositLeavesNothingOffTheGround()
        {
            Entity house = House(0f, 0f);
            Entity farm = SolarFarm(200f, 0f);
            Entity segment = Road(-200f);
            Entity pole = Pole(0f, 200f);
            RoadSegment before = Em.GetComponentData<RoadSegment>(segment);
            float nodeBefore = Em.GetComponentData<RoadNode>(before.Start).Position.y;

            GroundChange moved = Deposit(400f, 0.4f);
            GroundSettled settled = GroundSettling.Settle(Em, moved, DisasterHazard.Ground);

            Assert.That(Em.GetComponentData<Building>(house).GroundLevel, Is.EqualTo(GroundAt(0f, 0f)).Within(0.01f), "the house sits on the new ground");
            Assert.That(Em.GetComponentData<UtilityFacility>(farm).Position.y, Is.EqualTo(GroundAt(200f, 0f)).Within(0.01f), "so does the solar farm");
            Assert.That(Em.GetComponentData<UtilityPoint>(pole).Position.y, Is.EqualTo(GroundAt(0f, 200f)).Within(0.01f), "and the pole");
            RoadSegment after = Em.GetComponentData<RoadSegment>(segment);
            Assert.That(Em.GetComponentData<RoadNode>(after.Start).Position.y, Is.EqualTo(nodeBefore + 0.4f).Within(0.01f), "the road's ends rose with the ground");
            Assert.That(after.Curve.Position(0.5f).y, Is.EqualTo(before.Curve.Position(0.5f).y + 0.4f).Within(0.01f), "and its middle");
            Assert.That(settled.Reseated, Is.GreaterThanOrEqualTo(4));
            Assert.That(settled.Wrecked, Is.EqualTo(0), "0.4 m breaks nothing");
            Assert.That(DisasterDamage.StateOf(Em, house), Is.EqualTo(DamageState.Intact));
        }

        [Test]
        public void GroundThatMovesTooFarWrecks()
        {
            Entity house = House(0f, 0f);
            Entity farm = SolarFarm(200f, 0f);
            Entity segment = Road(-200f);
            Entity a = Pole(0f, 200f), b = Pole(50f, 200f);
            Entity line = Line(a, b);

            GroundChange moved = Deposit(400f, -3f);
            GroundSettled settled = GroundSettling.Settle(Em, moved, DisasterHazard.Ground, 7);

            Assert.That(DisasterDamage.StateOf(Em, house), Is.EqualTo(DamageState.Destroyed), "a house sunk 3 m is wrecked");
            Assert.That(Em.GetComponentData<Building>(house).GroundLevel, Is.EqualTo(GroundAt(0f, 0f)).Within(0.01f), "its ruin on the new ground");
            Assert.That(DisasterDamage.StateOf(Em, farm), Is.EqualTo(DamageState.Destroyed), "the solar farm too");
            Assert.That(DisasterDamage.IsCut(farm), Is.True, "out of use: the network solve leaves it out");
            Assert.That(DisasterDamage.StateOf(Em, segment), Is.EqualTo(DamageState.Destroyed), "the road");
            Assert.That(DisasterDamage.StateOf(Em, line), Is.EqualTo(DamageState.Destroyed), "the line its poles fell with");
            Assert.That(DisasterDamage.IsCut(line), Is.True);
            Assert.That(settled.Damage.Toll.Destroyed, Is.EqualTo(2), "the house and the solar farm count as buildings");
            Assert.That(settled.Damage.Facilities, Is.EqualTo(1));
        }

        [Test]
        public void ARowOfHousesRisesTogether()
        {
            var houses = new Entity[5];
            for (int i = 0; i < houses.Length; i++) houses[i] = House(i * 30f, 0f);
            GroundSettled settled = GroundSettling.Settle(Em, Deposit(400f, 0.7f), DisasterHazard.Ground);
            Assert.That(settled.Wrecked, Is.EqualTo(0), "0.7 m lifts a house whole");
            foreach (Entity e in houses) Assert.That(Em.GetComponentData<Building>(e).GroundLevel, Is.EqualTo(Ground + 0.7f).Within(0.01f));
        }

        [Test]
        public void TheBowlTakesEverythingInIt()
        {
            Entity house = House(0f, 0f);
            Entity farm = SolarFarm(100f, 0f);
            Entity segment = Road(-100f);
            Entity a = Pole(0f, 100f), b = Pole(0f, 400f);
            Entity line = Line(a, b);
            Entity service = Em.CreateEntity(typeof(ServiceBuilding));
            PersistentIds.Assign(Em, service);
            Em.SetComponentData(service, new ServiceBuilding { Id = 1, Position = new float2(-100f, 50f), Open = true });
            Entity outside = House(600f, 0f);

            GroundSettled dug = GroundSettling.ClearBowl(Em, 0f, 0f, 250f, DisasterHazard.Impact, 3);

            Assert.That(Em.Exists(house), Is.False, "the house");
            Assert.That(Em.Exists(farm), Is.False, "the solar farm");
            Assert.That(Em.Exists(segment), Is.False, "the road");
            Assert.That(Em.Exists(line), Is.False, "the line with an end in it");
            Assert.That(Em.Exists(a), Is.False, "the pole in it");
            Assert.That(Em.Exists(service), Is.False, "the service building");
            Assert.That(Em.Exists(outside), Is.True, "beyond the rim it stands");
            Assert.That(dug.Removed, Is.EqualTo(3), "house, solar farm and service building");
            Assert.That(dug.Damage.Toll.Destroyed, Is.EqualTo(3), "the toll counts all three");
            Assert.That(DisasterDamage.City.Count, Is.EqualTo(0), "nothing dug out is left to repair");
        }

        /// <summary>The road along z, put in a tunnel this far under the ground.</summary>
        Entity Tunnel(float z, float depth)
        {
            Entity segment = Road(z);
            RoadSegment s = Em.GetComponentData<RoadSegment>(segment);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            s.Curve.A.y -= depth;
            s.Curve.B.y -= depth;
            s.Curve.C.y -= depth;
            s.Curve.D.y -= depth;
            Em.SetComponentData(segment, s);
            foreach (Entity node in new[] { s.Start, s.End })
            {
                RoadNode n = Em.GetComponentData<RoadNode>(node);
                n.Position.y -= depth;
                Em.SetComponentData(node, n);
            }

            return segment;
        }

        [Test]
        public void ADeepTunnelLiesStillUnderLava()
        {
            Entity tunnel = Tunnel(0f, 40f), street = Road(100f);
            GroundSettling.Settle(Em, Deposit(400f, 6f), DisasterHazard.Ground, 3);
            DisasterDamage.At(Em, 0f, 50f, 400f, 1000, DisasterHazard.Ground, 3);

            Assert.That(DisasterDamage.StateOf(Em, street), Is.EqualTo(DamageState.Destroyed), "the street is buried");
            Assert.That(DisasterDamage.StateOf(Em, tunnel), Is.EqualTo(DamageState.Intact));
            RoadSegment s = Em.GetComponentData<RoadSegment>(tunnel);
            Assert.That(s.Curve.Position(0.5f).y, Is.EqualTo(Ground - 40f).Within(0.01f), "not lifted by the lava over it");
            Assert.That(Em.GetComponentData<RoadNode>(s.Start).Position.y, Is.EqualTo(Ground - 40f).Within(0.01f));
        }

        /// <summary>The road along z on a viaduct this high over the ground.</summary>
        Entity Viaduct(float z, float height)
        {
            Entity segment = Tunnel(z, -height);
            RoadSegment s = Em.GetComponentData<RoadSegment>(segment);
            s.Vertical = RoadVerticalMode.ConstantSlopeElevated;
            Em.SetComponentData(segment, s);
            return segment;
        }

        [Test]
        public void ADeckOverASlideStandsWhileItsSupportsDo()
        {
            Entity viaduct = Viaduct(0f, 14f), street = Road(100f);
            DamageSummary hit = DisasterDamage.Where(Em, (x, z) => 900, DisasterHazard.Ground, 3); // before the ground moves
            Assert.That(DisasterDamage.StateOf(Em, street), Is.GreaterThanOrEqualTo(DamageState.Unusable), "the street is buried");
            Assert.That(DisasterDamage.StateOf(Em, viaduct), Is.EqualTo(DamageState.Intact), "the deck is over it");
            Assert.That(hit.Roads, Is.EqualTo(1));
            GroundSettling.Settle(Em, Deposit(400f, 5f), DisasterHazard.Ground, 3);
            Assert.That(DisasterDamage.StateOf(Em, viaduct), Is.EqualTo(DamageState.Intact), "nor does the debris come up to it");

            DisasterDamage.Where(Em, (x, z) => 900, DisasterHazard.Shaking, 4);
            Assert.That(DisasterDamage.StateOf(Em, viaduct), Is.Not.EqualTo(DamageState.Intact), "other blows reach it");
        }

        [Test]
        public void GroundThatTakesTheLastMetresOfARoadIsChargedForThem()
        {
            Entity road = Road(0f);
            Terraformer.Deposit(m_Map, new float4(110f, -60f, 400f, 60f), _ => -5f, out GroundChange moved);
            GroundSettling.Settle(Em, moved, DisasterHazard.Ground, 3);
            DamageRecord r = DisasterDamage.RecordOf(Em, road);
            Assert.That(r, Is.Not.Null);
            Assert.That(r.State, Is.EqualTo(DamageState.Destroyed));
            Assert.That(r.Size, Is.InRange(30f, 100f), "of its 300 m");
        }

        [Test]
        public void ACraterTakesOnlyTheTunnelsItReaches()
        {
            Entity deep = Tunnel(0f, 60f);
            GroundChange shallow = Deposit(100f, -20f);
            GroundSettling.ClearBowl(Em, 0f, 0f, 90f, DisasterHazard.Impact, 4, shallow);
            GroundSettling.Settle(Em, shallow, DisasterHazard.Impact, 4);
            Assert.That(Em.Exists(deep), Is.True, "forty metres are left over it");
            Assert.That(DisasterDamage.StateOf(Em, deep), Is.EqualTo(DamageState.Intact));

            GroundChange more = Deposit(100f, -45f);
            GroundSettling.ClearBowl(Em, 0f, 0f, 90f, DisasterHazard.Impact, 5, more);
            Assert.That(Em.Exists(deep), Is.False, "the floor came down through it");
        }

        [Test]
        public void ALongRoadIsHitAtItsEndAndChargedForIt()
        {
            Entity road = Road(0f);
            DisasterDamage.At(Em, 150f, 0f, 90f, 1000, DisasterHazard.Impact, 6);
            DamageRecord r = DisasterDamage.RecordOf(Em, road);
            Assert.That(r, Is.Not.Null, "nothing reaches its middle, but its end is ruined");
            Assert.That(r.Size, Is.LessThan(150f), "less than half of its 300 m");
            Assert.That(r.X, Is.GreaterThan(100f), "the damage is there");
        }

        [Test]
        public void FacilitiesAreDamagedByEveryAreaBlow()
        {
            Entity farm = SolarFarm(0f, 0f);
            DamageSummary s = DisasterDamage.At(Em, 0f, 0f, 500f, 1000, DisasterHazard.Shaking, 9);
            Assert.That(s.Facilities, Is.EqualTo(1));
            Assert.That(DisasterDamage.StateOf(Em, farm), Is.EqualTo(DamageState.Destroyed));
            Assert.That(DisasterDamage.IsCut(farm), Is.True);
            Assert.That(s.Toll.Destroyed, Is.EqualTo(1));
            Assert.That(DisasterDamage.RecordOf(Em, farm).ValueCents, Is.EqualTo(50_000_000), "worth what it cost");
        }
    }
}
