using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>What the railway can bring the airports' fuel farms (issue #1421): the freight terminals' tank racks for oil, and the tracks that run to a farm.</summary>
    public sealed partial class AirportFuelSystem
    {
        /// <summary>Adds the tank racks and the sidings of <paramref name="plans"/>' farms to the map; nothing, and no look at the railway, without a farm.</summary>
        static void AddRail(EntityManager em, FuelMap map, IEnumerable<AirportPlan> plans)
        {
            var farms = new List<AirportPart>();
            foreach (AirportPlan plan in plans)
            {
                if (plan == null) continue;
                foreach (AirportPart farm in plan.Of(AirportPartKind.FuelFarm)) farms.Add(farm);
            }

            if (farms.Count == 0) return;
            double perHour = FreightPlaceRules.Current.Of(LoadingPlaceKind.TankRack)?.CubicMetresPerHour ?? 0;
            foreach ((Entity terminal, TerminalModel model) in FreightQueries.Any(em) ? FreightQueries.ModelsOf(em) : new List<(Entity, TerminalModel)>())
            {
                if (!model.Connected || model.Missing != null || model.Firm != 0) continue;   // a firm's own siding serves the firm
                FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
                double hours = TerminalBudget.HoursPerYear(TerminalBudget.HoursOf(t.OpenMinute, t.CloseMinute, t.Days)) / 365;
                foreach (TerminalPlace p in model.Places)
                {
                    if (p.Kind != LoadingPlaceKind.TankRack || p.Product != TankProduct.Oil) continue;
                    map.RailRacks.Add(new FuelSource
                    {
                        Kind = FuelSourceKind.Depot, At = new MapPoint((int)math.round(p.X), (int)math.round(p.Z)), LitresPerDay = FuelMap.RackLitresPerDay(p.Positions, perHour, hours),
                    });
                }
            }

            AerodromeRules r = AerodromeRules.Current;
            var ends = new List<long>();
            foreach ((long id, float _, float _) in TransportEditor.MapEdgeEnds(em, TrackNetwork.Rail)) ends.Add(id);
            List<(Entity segment, float2 at)> near = TracksInto(em, farms, (float)r.FuelJoinM, ends);
            if (near.Count == 0) return;
            var also = new List<Entity>();
            foreach ((Entity segment, float2 _) in near) also.Add(segment);
            HashSet<long> reached = FreightQueries.TracksFrom(em, also).Reached(ends);
            foreach ((Entity segment, float2 at) in near)
            {
                if (!reached.Contains((long)PersistentIds.Of(em, segment))) continue;
                map.RailSidings.Add(new FuelSource
                {
                    Kind = FuelSourceKind.MapEdge, At = new MapPoint((int)math.round(at.x), (int)math.round(at.y)), LitresPerDay = FuelMap.RackLitresPerDay(1, perHour, r.Cargo.AirsideHours),
                });
            }
        }

        /// <summary>The tracks laid to a farm (<see cref="FuelMap.IsSiding"/>), not in tunnels, each with where it comes to it, by persistent id.</summary>
        static List<(Entity segment, float2 at)> TracksInto(EntityManager em, List<AirportPart> farms, float within, List<long> mapEdge)
        {
            var near = new List<(Entity segment, float2 at)>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (em.HasComponent<RoadTunnel>(e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float4 b = s.Curve.BoundsXZ();
                bool close = false;
                foreach (AirportPart farm in farms)
                {
                    (float w, float d) = AirportPartCatalog.Size(farm);
                    float reach = within + math.length(new float2(w, d)) * 0.5f;
                    close |= farm.At.x >= b.x - reach && farm.At.x <= b.z + reach && farm.At.z >= b.y - reach && farm.At.z <= b.w + reach;
                }

                if (!close || SegmentCrossSection.Read(em, e).Network != TrackNetwork.Rail) continue;
                double best = double.MaxValue;
                float2 at = default;
                int samples = math.max(1, (int)math.ceil(s.Length / 5f));
                for (int i = 0; i <= samples; i++)
                {
                    float2 p = s.Curve.Position(i / (float)samples).xz;
                    foreach (AirportPart farm in farms)
                    {
                        double away = AirportFuel.DistanceToFarm(farm, (p.x, p.y));
                        if (away >= best) continue;
                        best = away;
                        at = p;
                    }
                }

                if (best > within) continue;
                double end = double.MaxValue;
                foreach (Entity node in new[] { s.Start, s.End })
                {
                    if (!em.HasBuffer<NodeSegment>(node) || em.GetBuffer<NodeSegment>(node, true).Length != 1 || mapEdge.Contains((long)PersistentIds.Of(em, node))) continue;
                    float2 p = em.GetComponentData<RoadNode>(node).Position.xz;
                    foreach (AirportPart farm in farms)
                    {
                        double away = AirportFuel.DistanceToFarm(farm, (p.x, p.y));
                        if (away >= end) continue;
                        end = away;
                        if (best > 0) at = p;
                    }
                }

                if (FuelMap.IsSiding(best, end, within)) near.Add((e, at));
            }

            near.Sort((a, b) => PersistentIds.Of(em, a.segment).CompareTo(PersistentIds.Of(em, b.segment)));
            return near;
        }
    }
}
