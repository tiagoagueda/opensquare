using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Platforms dug at finished tunnels in a city (#1679): stops on a road below ground, rescue platforms, monorail stations.</summary>
    public class TunnelHallEcsTests
    {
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
            m_World = new World("Tunnel Hall Test World");
            TunnelOperationsSession.Reset();
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            TunnelOperationsSession.Reset();
            m_World.Dispose();
        }

        /// <summary>A finished tunnel 800 m long, <paramref name="depth"/> metres below flat ground.</summary>
        Entity Tunnel(CrossSection section, TunnelLayout layout, float depth = 14f)
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-400, 40, 0), new float3(400, 40, 0)), section, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1));
            RoadSegment s = Em.GetComponentData<RoadSegment>(all[0]);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            s.Curve = Bezier3.Line(new float3(-400, 40 - depth, 0), new float3(400, 40 - depth, 0));
            Em.SetComponentData(all[0], s);
            Em.AddComponentData(all[0], new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = layout, Stretch = true });
            return all[0];
        }

        [Test]
        public void AStopIsDugWithItsStairsAndTakenAwayWithItsLastStop()
        {
            Entity road = Tunnel(RoadPresets.Get(RoadPresets.LocalStreet), TunnelLayout.SingleBore);
            TunnelHallEditor.Site site = TunnelHallEditor.PlanStop(Em, new float3(0, 40, 0), TunnelHallKind.StopLanes, 0f, null, true);
            Assert.That(site.Problem, Is.Null);
            Assert.That(site.TotalCents, Is.GreaterThan(0));
            Assert.That(site.Stairs, Is.Not.Empty);
            long before = Em.GetComponentData<RoadTunnel>(road).EquipmentCents;
            Entity hall = TunnelHallEditor.Build(Em, site, TerraformContext.ScenarioEditor);
            Assert.That(Em.GetComponentData<TunnelHall>(hall).Open, Is.True);
            Assert.That(Em.GetComponentData<RoadTunnel>(road).EquipmentCents, Is.EqualTo(before + site.Plan.EquipmentCents));

            List<(Entity, TransportFacility)> stops = new List<(Entity, TransportFacility)>();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(Em)) stops.Add((e, f));
            Assert.That(stops.Count, Is.EqualTo((site.Plan.Shape.PlatformLeft ? 1 : 0) + (site.Plan.Shape.PlatformRight ? 1 : 0)));
            foreach ((Entity e, TransportFacility f) in stops)
            {
                Assert.That(TunnelHallEditor.HallOf(Em, e), Is.EqualTo(hall));
                Assert.That(f.Position.y, Is.LessThan(30f), "on the platform, not in the street");
                foreach (TransitGraph.StopEntrance way in TunnelHallEditor.Access(Em, hall, f.Position)) Assert.That(way.InsideSeconds, Is.GreaterThan(5f));
            }

            Assert.That(TunnelHallEditor.PlanStop(Em, new float3(0, 40, 0), TunnelHallKind.StopLanes, 0f, null, true).Problem, Is.Not.Null, "one hall in a place");
            foreach ((Entity e, TransportFacility _) in stops) TransportEditor.Remove(Em, e);
            Assert.That(TunnelHallEditor.All(Em), Is.Empty);
            Assert.That(Em.GetComponentData<RoadTunnel>(road).EquipmentCents, Is.EqualTo(before));
        }

        [Test]
        public void AStopIsRefusedWithAReason()
        {
            var nowhere = new float3(0, 40, 0);
            Assert.That(TunnelHallEditor.PlanStop(Em, nowhere, TunnelHallKind.StopLanes, 0f, null, true).Problem, Is.Not.Null, "no tunnel");
            Tunnel(RoadPresets.Get(RoadPresets.LocalStreet), TunnelLayout.SingleBore, 6f);
            Assert.That(TunnelHallEditor.PlanStop(Em, nowhere, TunnelHallKind.StopLanes, 0f, null, true).Problem, Is.Not.Null, "too little ground over it");
            Assert.That(TunnelHallEditor.PlanRescue(Em, nowhere).Problem, Is.Not.Null, "no railway");
        }

        [Test]
        public void WorksCloseTheHallUntilTheyAreDone()
        {
            Tunnel(RoadPresets.Get(RoadPresets.LocalStreet), TunnelLayout.SingleBore);
            TunnelHallEditor.Site site = TunnelHallEditor.PlanStop(Em, new float3(0, 40, 0), TunnelHallKind.StopLanes, 0f, null, true);
            Entity hall = TunnelHallEditor.Build(Em, site, TerraformContext.Game);
            TunnelHall built = Em.GetComponentData<TunnelHall>(hall);
            Assert.That(built.Open, Is.False);
            Assert.That(TunnelHallEditor.Update(Em, built.WorksUntilMs - 1), Is.EqualTo(0));
            Assert.That(TunnelHallEditor.Update(Em, built.WorksUntilMs), Is.EqualTo(1));
            Assert.That(Em.GetComponentData<TunnelHall>(hall).Open, Is.True);
        }

        [Test]
        public void UndoFillsTheHallInWithItsStopsAndWorks()
        {
            Entity road = Tunnel(RoadPresets.Get(RoadPresets.LocalStreet), TunnelLayout.SingleBore);
            RoadTunnel before = Em.GetComponentData<RoadTunnel>(road);
            TunnelHallEditor.Site site = TunnelHallEditor.PlanStop(Em, new float3(0, 40, 0), TunnelHallKind.StopLanes, 0f, null, true);
            Entity hall = TunnelHallEditor.Build(Em, site, TerraformContext.Game);
            Assert.That(TunnelHallEditor.StopsIn(Em, hall), Is.Not.Empty);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.True);
            Assert.That(TunnelHallEditor.HallAt(Em, site.Middle, TunnelHallKind.StopBays), Is.EqualTo(Entity.Null), "another kind");
            Assert.That(TunnelHallEditor.HallAt(Em, site.Middle, TunnelHallKind.StopLanes), Is.EqualTo(hall));

            TunnelHallEditor.TakeBack(Em, hall, TunnelHallEditor.SegmentOf(Em, hall), site.Plan.UpkeepPerYearCents, site.Plan.LoadKw, Start);
            Assert.That(TunnelHallEditor.All(Em), Is.Empty);
            Assert.That(TransportEditor.Facilities(Em), Is.Empty);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
            RoadTunnel after = Em.GetComponentData<RoadTunnel>(road);
            Assert.That(after.EquipmentCents, Is.EqualTo(before.EquipmentCents));
            Assert.That(after.UpkeepPerYearCents, Is.EqualTo(before.UpkeepPerYearCents));
            Assert.That(after.LoadKw, Is.EqualTo(before.LoadKw).Within(0.01f));
        }

        [Test]
        public void UndoLeavesTheWorksALineBeingLaidWaitsFor()
        {
            Entity road = Tunnel(RoadPresets.Get(RoadPresets.LocalStreet), TunnelLayout.SingleBore);
            TunnelHallEditor.Site site = TunnelHallEditor.PlanStop(Em, new float3(0, 40, 0), TunnelHallKind.StopLanes, 0f, null, true);
            Entity hall = TunnelHallEditor.Build(Em, site, TerraformContext.Game);
            RoadWorks own = Em.GetComponentData<RoadWorks>(road);
            Assert.That((own.Kind, own.StartMs), Is.EqualTo((RoadWorksKind.Rebuild, Start)));
            Assert.That(TunnelOperationsSystem.WorksOnLines(Em, road), Is.False, "the hall's works alone");

            // A line is ordered while the hall is dug: its works join the hall's on this segment and follow them.
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, road);
            BoreLine line = default;
            int days = 0;
            bool found = false;
            foreach (BoreLine each in BoreLines.All)
            {
                if (TunnelOperationsSystem.PriceLine(Em, tunnel, each, true, TunnelRules.Current, out _, out days, out BoreLineWorks how) != null) continue;
                if (how != BoreLineWorks.Closed || days <= 0) continue;
                (line, found) = (each, true);
                break;
            }

            Assert.That(found, Is.True, "a line the tunnel can still be given, beside its traffic");
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, line, true, days, TerraformContext.Game), Is.True);
            RoadWorks merged = Em.GetComponentData<RoadWorks>(road);
            Assert.That((merged.Kind, merged.StartMs), Is.EqualTo((RoadWorksKind.Rebuild, Start)), "still the works the hall began");
            Assert.That(merged.Days, Is.GreaterThan(own.Days));
            Assert.That(TunnelOperationsSystem.WorksOnLines(Em, road), Is.True);

            // The hall is undone: the works stay, and the line does not join its network before they end.
            TunnelHallEditor.TakeBack(Em, hall, TunnelHallEditor.SegmentOf(Em, hall), site.Plan.UpkeepPerYearCents, site.Plan.LoadKw, Start);
            Assert.That(TunnelHallEditor.All(Em), Is.Empty);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.True, "the line's works go on");
            Assert.That(TunnelOperationsSystem.FinishLines(Em, Start), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel).Has(line), Is.True);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(line), Is.False);
        }

        [Test]
        public void HallsAreSaved()
        {
            Tunnel(RoadPresets.Get(RoadPresets.LocalStreet), TunnelLayout.SingleBore);
            TunnelHallEditor.Site site = TunnelHallEditor.PlanStop(Em, new float3(0, 40, 0), TunnelHallKind.StopBays, 0f, null, true);
            Assert.That(site.Problem, Is.Null);
            Entity hall = TunnelHallEditor.Build(Em, site, TerraformContext.Game);
            var sections = new SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelHallSaveSection() };
            using var other = new World("Tunnel Hall Load World");
            WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
            List<Entity> loaded = TunnelHallEditor.All(other.EntityManager);
            Assert.That(loaded.Count, Is.EqualTo(1));
            Assert.That(other.EntityManager.GetComponentData<TunnelHall>(loaded[0]), Is.EqualTo(Em.GetComponentData<TunnelHall>(hall)));
            Assert.That(TunnelHallEditor.WayOf(other.EntityManager, loaded[0]), Is.EqualTo(TunnelHallEditor.WayOf(Em, hall)));
            Assert.That(other.EntityManager.GetBuffer<StationEntrance>(loaded[0]).Length, Is.EqualTo(site.Stairs.Count));
        }

        [Test]
        public void RescuePlatformsAreForVeryLongTunnelsOnly()
        {
            Tunnel(RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 2, Electrification.Overhead, RailRules.Current)), TunnelLayout.TwinBore, 30f);
            Assert.That(TunnelHallEditor.PlanRescue(Em, new float3(0, 40, 0)).Problem, Is.Not.Null, "800 m: trains get out");
        }

        [Test]
        public void AMonorailCallsAtAStationBelowGround()
        {
            var points = new List<float3> { new float3(-1500, 0, 300), new float3(0, 0, 300), new float3(1500, 0, 300) };
            var above = new[] { float.NaN, 0f, float.NaN };
            Entity line = MonorailEditor.AddLine(Em, MonorailCatalog.Straddle, points, new[] { true, true, true }, null, 1, true, out string reason, out _, above);
            Assert.That(reason, Is.Null);
            int below = 0;
            foreach (MonorailSupport s in MonorailEditor.Supports(Em, line))
            {
                if (s.Station && MonorailEditor.IsBelow(s)) below++;
            }

            Assert.That(below, Is.EqualTo(1));
            Assert.That(LineTunnels.Has(Em, line), Is.True);
            Assert.That(LineTunnels.Holds(Em, line, 1500f), Is.True);
            Assert.That(LineTunnels.Holds(Em, line, 0f), Is.False);
        }
    }
}
