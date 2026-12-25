using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Tunnels over the years in a city (#1679): trains slowing at an entrance, renewal, incidents, new entrances, the save.</summary>
    public class TunnelRunningEcsTests
    {
        const float Mouth = 3000f, Slow = 40f;

        /// <summary>The speeds of one train running east through a tunnel mouth at x = 3000 with a 50 m hood: its most well before, at the hood, with its tail outside, and well inside.</summary>
        static (float before, float atHood, float tail, float inside, ulong ticks) Run(bool mouth, DetailMode detail)
        {
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 2, Electrification.Overhead, RailRules.Current));
            var input = new NetworkInput();
            float3[] at = { float3.zero, new float3(Mouth, 0, 0), new float3(9000, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 2; i++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = rail, Tunnel = i == 1 });
            }

            if (mouth) input.Segments[1].Mouths = new List<TunnelMouth> { new TunnelMouth(0f, true, Slow, 50f) };
            input.ShapeJunctions();
            TrafficNetwork network = TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
            int Track(float x)
            {
                for (int i = 0; i < network.Lanes.Count; i++)
                {
                    Lane lane = network.Lanes[i];
                    if (lane.Kind == LaneKind.Rail && lane.Path.PointAt(lane.Length).x > lane.Path.PointAt(0f).x && math.abs(lane.Path.PointAt(0f).x - x) < 30f) return i;
                }

                return -1;
            }

            var sim = new TrafficSim(network);
            sim.SetDetail(detail, default);
            AgentProfile train = AgentProfile.Train.Clone();
            train.MaxSpeed = 80f;
            int id = sim.AddTrip(TravelMode.Train, Track(0f), 5f, Track(Mouth), 5500f, 0, train);
            Assert.That(id, Is.GreaterThanOrEqualTo(0));
            float before = 0f, hood = 0f, tail = 0f, inside = 0f;
            ulong tick = 1;
            for (; tick < 600 * (ulong)SimConstants.TicksPerSecond; tick++)
            {
                sim.Step(tick);
                TrafficAgent agent = sim.Agents[id];
                if (agent.Finished) break;
                if (!agent.Spawned) continue;
                float x = network.PathOf(agent.CurrentStep.Traversable).PointAt(sim.CurrentDistance(agent)).x;
                float v = agent.Ticked ? agent.Speed : agent.CurrentSpeed;
                if (x < Mouth - 50f) before = math.max(before, v);
                else if (x < Mouth) hood = math.max(hood, v);
                else if (x > Mouth + 10f && x < Mouth + train.Length - 10f) tail = math.max(tail, v);
                else if (x > Mouth + train.Length + 1000f) inside = math.max(inside, v);
            }

            return (before, hood, tail, inside, tick);
        }

        [Test]
        public void ATrainIsDownToTheSafeSpeedAtTheHoodUntilItsTailIsIn()
        {
            (float before, float hood, float tail, float inside, ulong _) = Run(true, DetailMode.Everything);
            Assert.That(before, Is.GreaterThan(Slow + 5f));
            Assert.That(hood, Is.InRange(1f, Slow + 0.5f));
            Assert.That(tail, Is.InRange(1f, Slow + 0.5f));
            Assert.That(inside, Is.GreaterThan(Slow + 5f), "it speeds up again");
        }

        [Test]
        public void TheRunningTimeGrowsWhetherFollowedOrMovedByEvents()
        {
            foreach (DetailMode detail in new[] { DetailMode.Everything, DetailMode.Nothing })
            {
                Assert.That(Run(true, detail).ticks, Is.GreaterThan(Run(false, detail).ticks + 2 * (ulong)SimConstants.TicksPerSecond), detail.ToString());
            }
        }

        // ---- in a city

        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int i = 0; i < heights.Length; i++) heights[i] = 40f;
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Tunnel Running Test World");
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            TunnelOperationsSession.Reset();
            m_World.Dispose();
        }

        /// <summary>A finished tunnel 1500 m long of a kind of railway, 20 m below flat ground, on a map with a clock.</summary>
        Entity Tunnel(RailKind kind)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(kind, 2, Electrification.Overhead, RailRules.Current));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-750, 40, 0), new float3(750, 40, 0)), rail, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1));
            RoadSegment s = Em.GetComponentData<RoadSegment>(all[0]);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            Em.SetComponentData(all[0], s);
            Em.AddComponentData(all[0], new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.TwinBore, Stretch = true });
            return all[0];
        }

        static long At(int days) => Start + days * GameCalendar.MsPerDay;

        [Test]
        public void AnOlderTunnelIsPricedOnceAndItsEquipmentAges()
        {
            Entity e = Tunnel(RailKind.HighSpeed);
            TunnelOperationsSystem.Step(Em, At(0), 1, new TunnelRules(), null);
            RoadTunnel t = Em.GetComponentData<RoadTunnel>(e);
            Assert.That(t.EquipmentDay, Is.EqualTo(GameCalendar.DayNumber(At(0))));
            Assert.That(t.EquipmentCents, Is.GreaterThan(0));
            Assert.That(t.HoodStart, Is.EqualTo(0f), "no hood for free");
            long price = t.EquipmentCents;
            uint version = TunnelOperationsSession.UpkeepVersion;
            TunnelOperationsSystem.Step(Em, At(30), 1, new TunnelRules(), null, GameCalendar.DayNumber(At(0)));
            t = Em.GetComponentData<RoadTunnel>(e);
            Assert.That(t.EquipmentCents, Is.EqualTo(price));
            Assert.That(t.UpkeepPerYearCents, Is.GreaterThan(0));
            Assert.That(TunnelOperationsSession.UpkeepVersion, Is.Not.EqualTo(version), "a new month: the roads' upkeep is added up again");
        }

        [Test]
        public void APlannedRenewalClosesTheTunnelAndMakesItsEquipmentNew()
        {
            Entity e = Tunnel(RailKind.HighSpeed);
            var rules = new TunnelRules();
            TunnelOperationsSystem.Step(Em, At(0), 1, rules, null);
            TunnelOperationsSystem.PlanRenewal(Em, TunnelOperationsSystem.UnitOf(Em, e), GameCalendar.DayNumber(At(2)));
            TunnelOperationsSystem.Step(Em, At(1), 1, rules, null);
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.False);
            TunnelOperationsSystem.Step(Em, At(2), 1, rules, null);
            Assert.That(Em.GetComponentData<RoadWorks>(e).Kind, Is.EqualTo(RoadWorksKind.TunnelRenewal));
            Assert.That(Em.GetComponentData<RoadWorks>(e).Phased, Is.False, "no crossover: it closes whole");
            RoadTunnel t = Em.GetComponentData<RoadTunnel>(e);
            Assert.That(t.RenewalDay, Is.EqualTo(0));
            Assert.That(t.EquipmentDay, Is.GreaterThan(GameCalendar.DayNumber(At(2))));
        }

        [Test]
        public void ATrainFireAndATubeLeakCloseAndOpenAgain()
        {
            Entity e = Tunnel(RailKind.HighSpeed);
            var rules = new TunnelRules();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(Em, e);
            Assert.That(TunnelOperationsSystem.CanHappen(tunnel.Use, TunnelFireKind.PressureLoss, rules), Is.False);
            Assert.That(TunnelOperationsSystem.Ignite(Em, tunnel, TunnelFireKind.Train, At(0), rules, null), Is.True);
            Assert.That(TunnelOperationsSystem.ClosedByFire(Em), Has.Member(e));
            Assert.That(TunnelOperationsSystem.Reopen(Em, At(0) + 11 * GameCalendar.MsPerHour), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.Reopen(Em, At(1)), Is.EqualTo(1));
            Assert.That(TunnelOperationsSystem.Ignite(Em, tunnel, TunnelFireKind.PressureLoss, At(1), rules, null), Is.True);
            Assert.That(Em.GetComponentData<RoadTunnel>(e).Fire, Is.EqualTo(TunnelFireKind.PressureLoss));
            Assert.That(TunnelOperationsSession.Fires[(int)TunnelFireKind.Train], Is.EqualTo(1));
        }

        [Test]
        public void AHoodIsBuiltOverDaysAndSavedMeanwhile()
        {
            Entity e = Tunnel(RailKind.HighSpeed);
            TunnelRules rules = TunnelRules.Current;
            List<TunnelOperationsSystem.Tunnel> tunnels = TunnelOperationsSystem.Tunnels(Em);
            List<TunnelOperationsSystem.Entrance> slow = TunnelOperationsSystem.Entrances(Em, tunnels, rules, slowOnly: true);
            Assert.That(slow.Count, Is.EqualTo(2), "both ends of a fast line without hoods");
            Assert.That(TunnelOperationsSystem.Mouths(Em, tunnels)[e].Count, Is.EqualTo(2));
            TunnelPortalKind kind = TunnelPortalKind.Hood;
            float hood = 0f;
            Assert.That(TunnelOperationsSystem.PriceEntrance(Em, slow[0], rules, ref kind, ref hood, out long cents, out int days), Is.Null);
            Assert.That(cents, Is.GreaterThan(0));
            Assert.That(TunnelOperationsSystem.ChangeEntrance(Em, slow[0], kind, hood, days, rules), Is.False);
            Assert.That(TunnelOperationsSystem.PriceEntrance(Em, slow[0], rules, ref kind, ref hood, out _, out _), Is.Not.Null, "being rebuilt");

            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelRunningSaveSection() };
            using (var other = new World("Tunnel Running Load World"))
            {
                Core.Saving.WorldSaver.Restore(other.EntityManager, Core.Saving.WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
                using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(TunnelRunning));
                using NativeArray<TunnelRunning> after = loaded.ToComponentDataArray<TunnelRunning>(Allocator.Temp);
                Assert.That(after.Length, Is.EqualTo(1));
                Assert.That(after[0], Is.EqualTo(Em.GetComponentData<TunnelRunning>(e)));
            }

            TunnelOperationsSystem.Step(Em, At(days - 1), 1, rules, null);
            Assert.That(TunnelOperationsSystem.Entrances(Em, tunnels, rules, slowOnly: true).Count, Is.EqualTo(2));
            TunnelOperationsSystem.Step(Em, At(days), 1, rules, null);
            Assert.That(TunnelOperationsSystem.Entrances(Em, tunnels, rules, slowOnly: true).Count, Is.EqualTo(1), "trains no longer slow down at the new hood");
        }
    }
}
