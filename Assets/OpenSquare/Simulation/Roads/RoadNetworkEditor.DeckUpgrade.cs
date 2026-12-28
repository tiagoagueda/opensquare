using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Changing what a placed asset's deck carries (#823): its segments, the
    /// track joined to its ends, the trains on it, and the new cross-section
    /// put in place, the deck staying where it is and joined as it was.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>The segments of one deck of a placed asset, in the order of their persistent ids (the same on every machine).</summary>
        public static List<Entity> LandmarkDeckSegments(EntityManager em, int assetId, int deck)
        {
            var found = new List<(ulong id, Entity segment)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<LandmarkDeck> owners = query.ToComponentDataArray<LandmarkDeck>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (owners[i].AssetId != assetId || owners[i].Deck != deck) continue;
                found.Add((LaneNetworkSystem.SegmentKey(em, entities[i]), entities[i]));
            }

            found.Sort((a, b) => a.id.CompareTo(b.id));
            return found.ConvertAll(f => f.segment);
        }

        /// <summary>The deck's length, metres: its segments' together.</summary>
        public static float LandmarkDeckLength(EntityManager em, List<Entity> segments)
        {
            float metres = 0f;
            foreach (Entity s in segments)
            {
                if (em.Exists(s) && em.HasComponent<RoadSegment>(s)) metres += em.GetComponentData<RoadSegment>(s).Length;
            }

            return metres;
        }

        /// <summary>
        /// The railway track joined to a deck's two ends (segments of other
        /// roads or railways at its end nodes that carry track): whether at its
        /// start, its gauges, its power supply and its power system. A gauge
        /// changer takes any gauge and power and is left out.
        /// </summary>
        public static List<(bool AtStart, int Gauge, int Second, Core.Rail.Electrification Electrification, Core.Rail.PowerSystem Power)> TrackJoinedToDeck(EntityManager em, List<Entity> segments)
        {
            var joined = new List<(bool, int, int, Core.Rail.Electrification, Core.Rail.PowerSystem)>();
            var own = new HashSet<Entity>(segments);
            var starts = new HashSet<Entity>();
            var ends = new HashSet<Entity>();
            foreach (Entity s in segments)
            {
                if (!em.Exists(s)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s);
                starts.Add(data.Start);
                ends.Add(data.End);
            }

            // The deck runs start to end: its first node starts a segment and ends none, its last the other way.
            foreach ((HashSet<Entity> nodes, HashSet<Entity> others, bool atStart) in new[] { (starts, ends, true), (ends, starts, false) })
            {
                foreach (Entity node in nodes)
                {
                    if (others.Contains(node) || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) continue;
                    DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                    for (int i = 0; i < buffer.Length; i++)
                    {
                        Entity other = buffer[i].Segment;
                        if (own.Contains(other) || !em.Exists(other)) continue;
                        CrossSection section = SegmentCrossSection.Read(em, other);
                        if (section == null || RailSections.IsGaugeChanger(section)) continue;
                        if (RailSections.RailOf(section) is Core.Rail.RailCrossSection rail)
                        {
                            joined.Add((atStart, rail.GaugeMm, rail.SecondGaugeMm, rail.Electrification, rail.Power));
                        }
                    }
                }
            }

            return joined;
        }

        /// <summary>
        /// The kinds of train on a deck's track right now: each transit train
        /// whose vehicle stands on one of its lanes in the traffic simulation.
        /// Empty when the simulation is not running.
        /// </summary>
        public static List<TransitVehicleType> TrainsOnLandmarkDeck(EntityManager em, List<Entity> segments)
        {
            var trains = new List<TransitVehicleType>();
            World world = em.World;
            OpenSquare.Simulation.Traffic.TrafficSim sim = OpenSquare.Simulation.Traffic.TrafficSystem.Of(world);
            OpenSquare.Simulation.Transport.BusService buses = world?.GetExistingSystemManaged<OpenSquare.Simulation.Transport.TransportSystem>()?.Buses;
            if (sim == null || buses == null) return trains;

            var agents = new HashSet<int>();
            foreach (int lane in DeckRailLanes(em, segments, sim))
            {
                foreach (int agent in sim.QueueOf(lane)) agents.Add(agent);
            }

            if (agents.Count == 0) return trains;
            foreach (OpenSquare.Simulation.Transport.BusService.Line line in buses.Lines)
            {
                foreach (OpenSquare.Simulation.Transport.BusService.Run run in line.Runs)
                {
                    if (run.Agent >= 0 && agents.Contains(run.Agent)) trains.Add(line.TypeOf(run));
                }
            }

            return trains;
        }

        /// <summary>
        /// The kinds of vehicle of the transit lines routed over a deck's track
        /// (#823): each line whose way round (<see cref="OpenSquare.Simulation.Transport.BusService.WayOf"/>)
        /// takes one of its lanes, by its own type and the types of its mixed
        /// fleet, whether or not a train is on the deck now. Empty when the
        /// simulation is not running.
        /// </summary>
        public static List<TransitVehicleType> LinesOverLandmarkDeck(EntityManager em, List<Entity> segments)
        {
            var types = new List<TransitVehicleType>();
            World world = em.World;
            OpenSquare.Simulation.Traffic.TrafficSim sim = OpenSquare.Simulation.Traffic.TrafficSystem.Of(world);
            OpenSquare.Simulation.Transport.BusService buses = world?.GetExistingSystemManaged<OpenSquare.Simulation.Transport.TransportSystem>()?.Buses;
            if (sim == null || buses == null) return types;
            HashSet<int> lanes = DeckRailLanes(em, segments, sim);
            if (lanes.Count == 0) return types;
            foreach (OpenSquare.Simulation.Transport.BusService.Line line in buses.Lines)
            {
                bool over = false;
                foreach (int traversable in buses.WayOf(line))
                {
                    if (lanes.Contains(traversable)) { over = true; break; }
                }

                if (!over) continue;
                if (line.Type != null && !types.Contains(line.Type)) types.Add(line.Type);
                foreach (OpenSquare.Simulation.Transport.BusService.Run run in line.Runs)
                {
                    TransitVehicleType type = line.TypeOf(run);
                    if (type != null && !types.Contains(type)) types.Add(type);
                }
            }

            return types;
        }

        /// <summary>
        /// The railway lanes of a deck in the traffic simulation, by index (a
        /// lane's index is its traversable's): each lane of its segments, each
        /// way of a two-way track, found by its key (LaneNetworkBuilder.LaneKey).
        /// </summary>
        static HashSet<int> DeckRailLanes(EntityManager em, List<Entity> segments, OpenSquare.Simulation.Traffic.TrafficSim sim)
        {
            var keys = new HashSet<ulong>();
            foreach (Entity s in segments)
            {
                if (!em.Exists(s)) continue;
                ulong key = LaneNetworkSystem.SegmentKey(em, s);
                int count = SegmentCrossSection.Read(em, s)?.Lanes.Count ?? 0;
                for (int i = 0; i < count; i++)
                {
                    ulong lane = LaneNetworkBuilder.LaneKey(key, i);
                    keys.Add(lane);
                    keys.Add(lane ^ TrafficNetworkAdapter.ReverseKeyBit);
                }
            }

            var lanes = new HashSet<int>();
            IReadOnlyList<Core.Traffic.Lane> all = sim.Network.Lanes;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Kind == Core.Traffic.LaneKind.Rail && keys.Contains((ulong)all[i].RoadId)) lanes.Add(i);
            }

            return lanes;
        }

        /// <summary>
        /// Puts a new cross-section on a deck's segments in place (#823): the
        /// deck stays where it is and joined as it was. Its rebuild takes
        /// roadworks in the game (#152), as any road rebuilt, at the
        /// construction speed the rules set. False when the section is not valid
        /// or no segment is left.
        /// </summary>
        public static bool SetLandmarkDeckSection(EntityManager em, List<Entity> segments, CrossSection section, TerraformContext context)
        {
            if (section == null || section.Validate().Count > 0) return false;
            if ((Stations.PlatformGuard.SectionRefusal(em, segments, section) ?? Freight.FreightGuard.SectionRefusal(em, segments, section)) != null) return false;   // #1388, #1363: as SetCrossSection
            if (Transport.TransportEditor.StopSectionRefusal(em, segments, section) != null) return false;   // #1401
            if (BridgeSectionRefusal(em, segments, section) != null) return false;   // #1765
            var touched = new HashSet<Entity>();
            foreach (Entity segment in segments)
            {
                if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                CrossSection old = SegmentCrossSection.Read(em, segment);
                SegmentCrossSection.Write(em, segment, section.Clone());
                Transport.TransportEditor.RefitStreetStops(em, segment, old, section);   // #1401
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float reworked = RoadWorksSystem.ReworkedWidth(old, section);
                if (reworked > 0f && context == TerraformContext.Game)
                {
                    bool phased = section.Lanes.Count >= 2;
                    int days = RoadWorksRules.Current.RebuildDays(section.Class, data.Length, reworked, phased);
                    RoadWorksSystem.Start(em, segment, RoadWorksKind.Rebuild, days, phased, context);
                }

                touched.Add(data.Start);
                touched.Add(data.End);
            }

            if (touched.Count == 0) return false;
            Commit(em, touched);
            return true;
        }
    }
}
