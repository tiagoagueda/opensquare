using System;
using System.Collections.Generic;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The city's roads as a low-traffic neighbourhood sees them (issues #319 and #735): what
    /// <see cref="LowTrafficPlan"/> and <see cref="LowTrafficEffect"/> work on, for the district
    /// policy and for an area drawn on the map.
    /// </summary>
    public sealed class LowTrafficStreets
    {
        /// <summary>Every road lorries and cars can use, in the entity query's order.</summary>
        public readonly List<LowTrafficPlan.Street> Streets = new List<LowTrafficPlan.Street>();

        /// <summary>Each road by its persistent key, and the middle of each, beside <see cref="Streets"/>.</summary>
        public readonly Dictionary<ulong, Entity> ByKey = new Dictionary<ulong, Entity>();
        public readonly List<float2> Middles = new List<float2>();

        /// <summary>The filters standing already.</summary>
        public readonly List<PolicyFilter> Standing = new List<PolicyFilter>();

        /// <summary>Which roads could be a neighbourhood's own: the municipality's local streets.</summary>
        readonly List<bool> m_Local = new List<bool>();

        /// <summary>Reads the roads; none is inner until <see cref="Choose"/>.</summary>
        public static LowTrafficStreets Read(EntityManager em)
        {
            var read = new LowTrafficStreets();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);

            // Node numbers in persistent id order, so the plan (its ties) is the same after a load.
            var nodeKeys = new SortedSet<ulong>();
            foreach (Entity s in segments)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(s);
                nodeKeys.Add(LaneNetworkSystem.SegmentKey(em, data.Start));
                nodeKeys.Add(LaneNetworkSystem.SegmentKey(em, data.End));
            }

            var nodeNumber = new Dictionary<ulong, int>();
            foreach (ulong k in nodeKeys) nodeNumber[k] = nodeNumber.Count;

            foreach (Entity s in segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, s);
                if (!CarriesLorries(section)) continue; // footways and railways are not streets here
                RoadSegment data = em.GetComponentData<RoadSegment>(s);
                ulong key = LaneNetworkSystem.SegmentKey(em, s);
                var lanes = new List<(LaneType, LaneDirection)>();
                bool forward = false, back = false;
                foreach (LaneSpec lane in section.Lanes)
                {
                    lanes.Add((lane.Type, lane.Direction));
                    if ((lane.Type.Allowed() & VehicleMask.Car) == 0) continue;
                    forward |= lane.Direction != LaneDirection.Backward;
                    back |= lane.Direction != LaneDirection.Forward;
                }

                bool atStart = false, atEnd = false;
                if (em.HasComponent<RoadModalFilter>(s))
                {
                    RoadModalFilter filter = em.GetComponentData<RoadModalFilter>(s);
                    atStart = (filter.AtStart & VehicleMask.Car) != 0;
                    atEnd = (filter.AtEnd & VehicleMask.Car) != 0;
                    if (atStart) read.Standing.Add(new PolicyFilter(key, true));
                    if (atEnd) read.Standing.Add(new PolicyFilter(key, false));
                }

                read.ByKey[key] = s;
                read.Middles.Add(data.Curve.Position(0.5f).xz);
                read.m_Local.Add(section.Class == RoadClass.Local && !RoadCosts.IsState(section));
                read.Streets.Add(new LowTrafficPlan.Street
                {
                    Key = key,
                    Start = nodeNumber[LaneNetworkSystem.SegmentKey(em, data.Start)],
                    End = nodeNumber[LaneNetworkSystem.SegmentKey(em, data.End)],
                    Filterable = ModalFilters.CanFilter(lanes),
                    Filtered = atStart || atEnd,
                    Length = data.Length,
                    OneWay = (sbyte)(forward == back ? 0 : forward ? 1 : -1),
                });
            }

            return read;
        }

        /// <summary>Makes the municipality's local streets with their middle where <paramref name="inside"/> says so the inner ones; how many there are.</summary>
        public int Choose(Func<float2, bool> inside)
        {
            int inner = 0;
            for (int i = 0; i < Streets.Count; i++)
            {
                LowTrafficPlan.Street s = Streets[i];
                s.Inner = m_Local[i] && inside(Middles[i]);
                Streets[i] = s;
                if (s.Inner) inner++;
            }

            return inner;
        }

        /// <summary>The node a filter stands at.</summary>
        public static Entity NodeOf(EntityManager em, Entity segment, bool atStart)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            return atStart ? data.Start : data.End;
        }

        /// <summary>
        /// The mean traffic of an area's local streets now (<see cref="NoiseSession.Average"/>, the
        /// vehicles counted on each street), as vehicles an hour.
        /// </summary>
        public static StreetFlow Flow(EntityManager em, LowTrafficStreets streets)
        {
            var sum = new StreetFlow.Sum();
            // In key order: the sum goes into the save, so it may not depend on the query's order.
            var keys = new List<ulong>();
            foreach (LowTrafficPlan.Street s in streets.Streets)
            {
                if (s.Inner) keys.Add(s.Key);
            }

            keys.Sort();
            foreach (ulong key in keys)
            {
                Entity e = streets.ByKey[key];
                NoiseSession.Average.TryGetValue(e, out SegmentTraffic traffic);
                CrossSection section = SegmentCrossSection.Read(em, e);
                float speed = section != null && section.SpeedLimit > 0f ? section.SpeedLimit : 50f / 3.6f;
                sum.Add(em.GetComponentData<RoadSegment>(e).Length, speed, traffic.Light, traffic.Heavy);
            }

            return sum.Mean;
        }

        /// <summary>Whether any lane of a cross-section is one lorries may drive on (a footway or a railway has none).</summary>
        internal static bool CarriesLorries(CrossSection section)
        {
            if (section?.Lanes == null) return false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if ((lane.Type.Allowed() & VehicleMask.Lorry) != 0) return true;
            }

            return false;
        }
    }
}
