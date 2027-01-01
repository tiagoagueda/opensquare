using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>A foot or cycle tunnel's night closing (#1679), on each of its segments. Minutes of the day.</summary>
    public struct PathTunnelHours : IComponentData
    {
        public short ShutFrom, ShutTo;

        /// <summary>Shut now: its lanes take nobody (<see cref="RoadWorksSystem.Closures"/>).</summary>
        public bool Shut;
    }

    /// <summary>
    /// Shuts foot and cycle tunnels for the night and opens them in the morning (#1679). At paces whose
    /// day lasts a few minutes only (<see cref="StreetClock.IsDecoupled"/>) they stay open: the
    /// people in the streets have no night there.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(LaneNetworkSystem))]
    public partial class PathTunnelHoursSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate<PathTunnelHours>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (clock.Tick % SimConstants.TicksPerSecond != 0) return;
            CompleteDependency();
            Follow(EntityManager, clock);
        }

        /// <summary>Shuts and opens what the clock says; how many segments changed.</summary>
        public static int Follow(EntityManager em, in SimClock clock)
        {
            long ms = clock.CalendarMs - GameCalendar.DayNumber(clock.CalendarMs) * GameCalendar.MsPerDay;
            int minute = (int)(ms / GameCalendar.MsPerMinute);
            bool nights = !StreetClock.IsDecoupled(clock.Pace);
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<PathTunnelHours>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            var changed = new HashSet<Entity>();
            int n = 0;
            foreach (Entity e in entities)
            {
                PathTunnelHours h = em.GetComponentData<PathTunnelHours>(e);
                bool shut = nights && NightClosing.IsShut(h.ShutFrom, h.ShutTo, minute);
                if (shut == h.Shut) continue;
                h.Shut = shut;
                em.SetComponentData(e, h);
                changed.Add(em.GetComponentData<RoadSegment>(e).Start);
                n++;
            }

            if (n > 0) RoadNetworkEditor.Touch(em, changed);
            return n;
        }

        /// <summary>The segments shut for the night now, in saved order.</summary>
        public static List<Entity> Shut(EntityManager em)
        {
            var shut = new List<Entity>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<PathTunnelHours>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (em.GetComponentData<PathTunnelHours>(e).Shut) shut.Add(e);
            }

            shut.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            return shut;
        }

        /// <summary>The foot or cycle tunnel nearest a point within a radius, whole; null when there is none.</summary>
        public static TunnelOperationsSystem.Tunnel Find(EntityManager em, Unity.Mathematics.float3 point, float radius)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            float bestDistance = radius;
            foreach (Entity e in entities)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                float d = Unity.Mathematics.math.sqrt(Bezier3.DistanceSqXZ(curve.Position(curve.ClosestT(point)), point));
                if (d <= bestDistance && (best == Entity.Null || d < bestDistance || RoadNetworkEditor.CompareOrder(em, e, best) < 0)
                    && UndergroundTunnels.UseOf(SegmentCrossSection.Read(em, e)) == TunnelUse.FootCycle)
                {
                    bestDistance = d;
                    best = e;
                }
            }

            return best == Entity.Null ? null : TunnelOperationsSystem.TunnelOf(em, best);
        }

        /// <summary>Gives a tunnel its night closing; the same minute twice takes it away. Shuts or opens it at the next second.</summary>
        public static void Set(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, int from, int to)
        {
            var opened = new HashSet<Entity>();
            foreach (Entity e in tunnel.Segments)
            {
                bool had = em.HasComponent<PathTunnelHours>(e);
                bool shut = had && em.GetComponentData<PathTunnelHours>(e).Shut;
                if (from == to)
                {
                    if (!had) continue;
                    em.RemoveComponent<PathTunnelHours>(e);
                    if (shut) opened.Add(em.GetComponentData<RoadSegment>(e).Start);
                    continue;
                }

                var hours = new PathTunnelHours { ShutFrom = (short)from, ShutTo = (short)to, Shut = shut };
                if (had) em.SetComponentData(e, hours);
                else em.AddComponentData(e, hours);
            }

            if (opened.Count > 0) RoadNetworkEditor.Touch(em, opened);
        }
    }

    /// <summary>Foot and cycle tunnels' night closing (#1679), by segment, after the tunnels. Saves from before it have none.</summary>
    [SaveSection]
    public sealed class PathTunnelHoursSaveSection : SaveSection
    {
        public override string Id => "roads.path-tunnel-hours";
        public override int Version => 1;
        public override int Order => 106;

        public override void Write(SaveWriter w)
        {
            List<Entity> segments = w.Owned(ComponentType.ReadOnly<PathTunnelHours>());
            w.Out.Write(segments.Count);
            foreach (Entity e in segments)
            {
                PathTunnelHours h = w.EntityManager.GetComponentData<PathTunnelHours>(e);
                w.WriteEntity(e);
                w.Out.Write(h.ShutFrom);
                w.Out.Write(h.ShutTo);
                w.Out.Write(h.Shut);
            }
        }

        public override void Read(SaveReader r)
        {
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var h = new PathTunnelHours { ShutFrom = r.In.ReadInt16(), ShutTo = r.In.ReadInt16(), Shut = r.In.ReadBoolean() };
                if (e != Entity.Null && r.EntityManager.Exists(e) && r.EntityManager.HasComponent<RoadSegment>(e)) r.EntityManager.AddComponentData(e, h);
            }
        }
    }
}
