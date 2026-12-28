using System.Collections.Generic;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Singleton holding the current <see cref="LaneNetwork"/>: the interface
    /// traffic and pathfinding read lanes, turns, conflicts and junction control
    /// from. Replaced (never changed in place) whenever the road graph changes,
    /// so a reader holding the old one keeps a consistent picture for its tick.
    /// </summary>
    public sealed class LaneNetworkSingleton : IComponentData
    {
        public LaneNetwork Network;

        /// <summary>Road entity of each segment index in <see cref="Network"/>, so lanes map back to roads.</summary>
        public Entity[] Segments;

        /// <summary>Road node entity of each junction index.</summary>
        public Entity[] Nodes;

        /// <summary>The heavy-traffic bans the lanes were built with (<see cref="LaneNetworkSystem.LorryBanStamp"/>, issue #167).</summary>
        public ulong LorryBanStamp;

        /// <summary>The speed limit policies the lanes were built with (<see cref="LaneNetworkSystem.SpeedCapStamp"/>, issue #319).</summary>
        public ulong SpeedCapStamp;

        /// <summary>The lane controls the lanes were built with (<see cref="LaneControlEditor.Stamp"/>, issue #926): reversible lanes run their way now.</summary>
        public ulong LaneControlStamp;

        /// <summary>The tram stops the lanes were built round (<see cref="Transport.TransportEditor.StreetStopStamp"/>, issue #1286).</summary>
        public ulong StreetStopStamp;

        /// <summary>The version of stops and lines <see cref="StreetStopStamp"/> was last worked out at: only saves working it out again.</summary>
        public uint StopVersion;

        /// <summary>The hatched islands over junctions the turns were made round (#1406), and the surface layer's version when last compared.</summary>
        public ulong HatchStamp;
        public uint HatchVersion;

        /// <summary>
        /// The junctions as built, for the next build to reuse those a road edit did not touch
        /// (issue #1081). Only saves time: a build with it gives the same lanes as one without, so a
        /// loaded game, which starts without it, numbers its lanes as the saved one did. Not saved.
        /// </summary>
        public JunctionCache Junctions;
    }

    /// <summary>
    /// Rebuilds the lane network after road edits, at the start of the tick
    /// right after commands are applied, so every system in the tick sees lanes
    /// that match the roads. Deterministic: entities are visited in persistent
    /// id order, so a loaded game numbers its lanes as the saved one did.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    public partial class LaneNetworkSystem : SystemBase
    {
        EntityQuery m_NetworkQuery;

        protected override void OnCreate()
        {
            m_NetworkQuery = GetEntityQuery(typeof(RoadNetwork));
        }

        protected override void OnUpdate()
        {
            if (!m_NetworkQuery.TryGetSingleton(out RoadNetwork network))
            {
                return;
            }

            LaneNetworkSingleton current = Get(EntityManager);
            // A city import's streets still coming (issue #1100): the lanes are built once, after its last batch.
            if (current != null && RoadImport.Holding(EntityManager))
            {
                return;
            }

            // The hatched islands move with an edited road first, or the lanes would be built again a tick later (issue #1406).
            World.GetExistingSystemManaged<Surfaces.SurfaceLayerSystem>()?.KeepOnRoads();

            if (current != null && current.Network.RoadVersion == network.Version && current.LorryBanStamp == LorryBanStamp()
                && current.SpeedCapStamp == SpeedCapStamp() && current.LaneControlStamp == LaneControlEditor.Stamp(EntityManager)
                && SameStops(current) && RoadPaintRules.SameHatching(EntityManager, current))
            {
                return;
            }

            Rebuild(EntityManager);
        }

        /// <summary>Whether the lanes were built round the tram stops there are now (issue #1286); looked at only when a stop or line changed.</summary>
        bool SameStops(LaneNetworkSingleton current)
        {
            uint version = Transport.TransportEditor.Version(EntityManager);
            if (version == current.StopVersion) return true;
            ulong stamp = Transport.TransportEditor.StreetStopStamp(Transport.TransportEditor.StopsInStreets(EntityManager), EntityManager) ^
                Transport.TransportEditor.ParkingTakenStamp(Transport.TransportEditor.ParkingTakenBySegment(EntityManager), EntityManager) ^ // #1403
                Transport.TransportEditor.BusTracksStamp(Transport.TransportEditor.BusTracksBySegment(EntityManager), EntityManager) ^ // #1558
                Transport.TransportEditor.RaisedRoadsStamp(Transport.TransportEditor.RaisedRoadsBySegment(EntityManager), EntityManager); // #1562
            if (stamp != current.StreetStopStamp) return false;
            current.StopVersion = version;
            return true;
        }

        /// <summary>The current lane network singleton, or null before any road exists.</summary>
        public static LaneNetworkSingleton Get(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(LaneNetworkSingleton));
            return query.IsEmpty ? null : em.GetComponentData<LaneNetworkSingleton>(query.GetSingletonEntity());
        }

        /// <summary>Builds the lane network from the road entities now and stores it as the singleton.</summary>
        public static LaneNetworkSingleton Rebuild(EntityManager em)
        {
            NetworkInput input = ReadInput(em, out Entity[] segments, out Entity[] nodes, out ulong stops);
            JunctionCache junctions = Get(em)?.Junctions ?? new JunctionCache();
            var singleton = new LaneNetworkSingleton
            {
                Network = LaneNetworkBuilder.Build(input, junctions),
                Junctions = junctions,
                Segments = segments,
                Nodes = nodes,
                LorryBanStamp = LorryBanStamp(),
                SpeedCapStamp = SpeedCapStamp(),
                LaneControlStamp = LaneControlEditor.Stamp(em), // issue #926
                StreetStopStamp = stops, // issue #1286
                StopVersion = Transport.TransportEditor.Version(em),
                HatchStamp = RoadPaintRules.HatchStamp(em), // issue #1406
                HatchVersion = RoadPaintRules.Version(em),
            };

            using EntityQuery query = em.CreateEntityQuery(typeof(LaneNetworkSingleton));
            if (query.IsEmpty)
            {
                Entity entity = em.CreateEntity();
                em.SetName(entity, "LaneNetwork");
                em.AddComponentData(entity, singleton);
            }
            else
            {
                em.SetComponentData(query.GetSingletonEntity(), singleton);
            }

            return singleton;
        }

        /// <summary>
        /// The key a road segment's lanes are keyed by (<see cref="LaneNetworkBuilder.LaneKey"/>):
        /// its persistent id, the same after a save and load, so lanes, kerbs and chargers keep
        /// their keys and saved traffic finds its lanes again. A segment without one (made by
        /// hand in a test) is keyed by its entity, in the top half of the range.
        /// </summary>
        public static ulong SegmentKey(EntityManager em, Entity segment)
        {
            ulong id = em.HasComponent<PersistentId>(segment) ? em.GetComponentData<PersistentId>(segment).Value : 0;
            return id != 0 ? id : (1UL << 63) | ((ulong)(uint)segment.Index << 32) | (uint)segment.Version;
        }

        /// <summary>
        /// What the lanes' heavy-traffic bans depend on (issue #167, <see cref="Core.Traffic.LorryBans.Stamp"/>):
        /// the roads' own bans, the heavy-traffic policies in force and, while any is, the district
        /// layer and the districts. The lanes are rebuilt when it changes; 0 with no map.
        /// </summary>
        public static ulong LorryBanStamp()
        {
            if (!Core.Terrain.MapSession.HasMap)
            {
                return 0;
            }

            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            uint districts = unchecked(map.DistrictCells.Revision * 65599u + map.Districts.Revision);
            return Core.Traffic.LorryBans.Stamp(map.LorryBans, PolicySession.Book, PolicySession.Catalog, districts);
        }

        /// <summary>
        /// What the lanes' speed limits under policies depend on (issue #319,
        /// <see cref="PolicyEffects.SpeedCapStamp"/>): the speed limit policies in force and,
        /// while one is in force in a district, the district layer. The lanes are rebuilt when it changes.
        /// </summary>
        public static ulong SpeedCapStamp()
        {
            uint districts = Core.Terrain.MapSession.HasMap
                ? unchecked(Core.Terrain.MapSession.Current.DistrictCells.Revision * 65599u + Core.Terrain.MapSession.Current.Districts.Revision)
                : 0u;
            return PolicyEffects.SpeedCapStamp(PolicySession.Book, PolicySession.Catalog, districts);
        }

        /// <summary>
        /// A road's cross-section under the speed limit policies in force where its middle lies
        /// (issue #319, <see cref="PolicyMechanism.SpeedLimit"/>): local streets and collectors
        /// keep to the lower limit; faster roads, footways, railways and the state's roads keep theirs.
        /// The road itself is not changed: repealing the policy gives its own limit back.
        /// </summary>
        static CrossSection WithSpeedPolicy(CrossSection section, in RoadSegment data)
        {
            if (section == null || PolicySession.Book.Count == 0 || !PolicyEffects.SpeedCapApplies(section.Class)
                || RailSections.RailOf(section) != null || RoadCosts.IsState(section))
            {
                return section;
            }

            byte district = 0;
            if (Core.Terrain.MapSession.HasMap)
            {
                Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
                district = Core.Terrain.Layers.DistrictLayer.At(map, data.Curve.Position(0.5f).xz);
                if (!map.Districts.Contains(district)) district = 0;
            }

            int cap = PolicyEffects.SpeedCapKmh(PolicySession.Book, PolicySession.Catalog, district);
            float limit = PolicyEffects.CappedLimit(section.SpeedLimit, cap);
            return limit < section.SpeedLimit ? section.WithSpeedLimit(limit) : section;
        }

        /// <summary>
        /// The heavy-traffic ban on a road (issue #167): the stricter of its own (by
        /// <see cref="SegmentKey"/>, <see cref="Core.Traffic.LorryBans"/>) and the heavy-traffic
        /// policy of the district its middle lies in. A policy is the municipality's, so it leaves
        /// the state's roads (motorways, trunk roads) open; <paramref name="section"/> is the
        /// road's cross-section, read when not given. In a town with lorry routes (issue #736,
        /// <paramref name="anyRoute"/>: <see cref="AnyLorryRoute"/>, looked up when not given) its other
        /// local streets and collectors are for access only (<see cref="Core.Traffic.LorryBans.UnderRoutes"/>).
        /// </summary>
        public static Core.Traffic.LorryBan LorryBanOf(EntityManager em, Entity segment, CrossSection section = null, bool? anyRoute = null)
        {
            if (!Core.Terrain.MapSession.HasMap || !em.HasComponent<RoadSegment>(segment))
            {
                return Core.Traffic.LorryBan.None;
            }

            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            Core.Traffic.LorryBan district = Core.Traffic.LorryBan.None;
            if (Core.Traffic.LorryBans.AnyPolicy(PolicySession.Book, PolicySession.Catalog) &&
                !RoadCosts.IsState(section ?? SegmentCrossSection.Read(em, segment)))
            {
                float3 middle = em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f);
                byte id = Core.Terrain.Layers.DistrictLayer.At(map, middle.xz);
                id = map.Districts.Contains(id) ? id : (byte)0;
                district = Core.Traffic.LorryBans.DistrictBan(PolicySession.Book, PolicySession.Catalog, id);
            }

            Core.Traffic.LorryBan ban = map.LorryBans.For(SegmentKey(em, segment), district);
            if (ban != Core.Traffic.LorryBan.None || !(anyRoute ?? AnyLorryRoute(em)))
            {
                return ban;
            }

            section ??= SegmentCrossSection.Read(em, segment);
            return section == null || section.Network != TrackNetwork.Road ? ban
                : Core.Traffic.LorryBans.UnderRoutes(ban, true, section.Class, RoadCosts.IsState(section));
        }

        /// <summary>
        /// Whether some road there is now is a lorry route (issue #736). A route whose road was
        /// demolished does not count, so removing the last one opens the streets again.
        /// </summary>
        public static bool AnyLorryRoute(EntityManager em)
        {
            if (!Core.Terrain.MapSession.HasMap || !Core.Terrain.MapSession.Current.LorryBans.HasRoutes)
            {
                return false;
            }

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            Core.Traffic.LorryBans bans = Core.Terrain.MapSession.Current.LorryBans;
            foreach (Entity segment in segments)
            {
                if (bans.OfRoad(SegmentKey(em, segment)) == Core.Traffic.LorryBan.Route) return true;
            }

            return false;
        }

        /// <summary>
        /// A segment's cross-section while it is closed for works: the same
        /// strips, all roadworks (<see cref="LaneType.Construction"/>), which no
        /// vehicle, train or walker uses. Lane count and keys stay as they are.
        /// </summary>
        public static CrossSection ClosedForWorks(CrossSection section)
        {
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                lane.Type = LaneType.Construction;
                lane.Turns = TurnMask.None;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>
        /// As <see cref="ClosedForWorks(CrossSection)"/>, closing only the strips
        /// marked in <paramref name="closedStrips"/> (phased works,
        /// <see cref="RoadWorksSystem.Closures"/>); null closes them all.
        /// </summary>
        public static CrossSection ClosedForWorks(CrossSection section, bool[] closedStrips)
        {
            if (closedStrips == null)
            {
                return ClosedForWorks(section);
            }

            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count && i < closedStrips.Length; i++)
            {
                if (!closedStrips[i])
                {
                    continue;
                }

                LaneSpec lane = copy.Lanes[i];
                lane.Type = LaneType.Construction;
                lane.Turns = TurnMask.None;
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        /// <summary>Roads in the order they were made (persistent id), which a loaded game keeps; entities without an id after, by index.</summary>
        static Entity[] InSavedOrder(EntityManager em, Entity[] entities)
        {
            var keys = new ulong[entities.Length];
            for (int i = 0; i < entities.Length; i++)
            {
                ulong id = em.HasComponent<PersistentId>(entities[i]) ? em.GetComponentData<PersistentId>(entities[i]).Value : 0;
                keys[i] = id != 0 ? id : (1UL << 63) | (uint)entities[i].Index;
            }

            System.Array.Sort(keys, entities);
            return entities;
        }

        /// <summary>Reads the road graph into the builder's input, in the order the roads were made.</summary>
        public static NetworkInput ReadInput(EntityManager em, out Entity[] segmentEntities, out Entity[] nodeEntities) =>
            ReadInput(em, out segmentEntities, out nodeEntities, out _);

        static NetworkInput ReadInput(EntityManager em, out Entity[] segmentEntities, out Entity[] nodeEntities, out ulong stopStamp)
        {
            var input = new NetworkInput
            {
                Side = GameSetup.Current.TrafficSides.Road,
                TramSide = GameSetup.Current.TrafficSides.Tram,
                RoadVersion = RoadNetworkEditor.GetVersion(em),
            };

            using EntityQuery nodeQuery = em.CreateEntityQuery(typeof(RoadNode));
            using NativeArray<Entity> nodes = nodeQuery.ToEntityArray(Allocator.Temp);
            nodeEntities = InSavedOrder(em, nodes.ToArray());
            var nodeIndex = new Dictionary<Entity, int>(nodeEntities.Length);
            foreach (Entity node in nodeEntities)
            {
                nodeIndex[node] = input.Nodes.Count;
                List<float2> outline = null;
                if (em.HasBuffer<JunctionOutline>(node))
                {
                    DynamicBuffer<JunctionOutline> buffer = em.GetBuffer<JunctionOutline>(node, isReadOnly: true);
                    if (buffer.Length >= 3)
                    {
                        outline = new List<float2>(buffer.Length);
                        for (int i = 0; i < buffer.Length; i++)
                        {
                            outline.Add(buffer[i].Point);
                        }
                    }
                }

                input.Nodes.Add(new NetworkInput.Node
                {
                    Position = em.GetComponentData<RoadNode>(node).Position,
                    Outline = outline,
                });
            }

            using EntityQuery segmentQuery = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> segments = segmentQuery.ToEntityArray(Allocator.Temp);
            segmentEntities = InSavedOrder(em, segments.ToArray());
            // Segments closed for works (roads and tunnels being built, the roads over a cut and cover trench,
            // rebuilds and repairs, all or half at a time) keep their lanes as roadworks.
            Dictionary<Entity, bool[]> closed = RoadWorksSystem.Closures(em);
            // Road tunnels' dangerous-goods categories (issue #235): their lanes keep out the loads each forbids.
            List<Underground.TunnelOperationsSystem.Tunnel> tunnels = Underground.TunnelOperationsSystem.Tunnels(em);
            Dictionary<Entity, Core.Underground.TunnelAdr> dangerousGoods = Underground.TunnelOperationsSystem.Categories(tunnels);
            // Entrances trains slow down for: too short a hood for the line's speed (#1679).
            Dictionary<Entity, List<Core.Underground.SlowMouth>> mouths = Underground.TunnelOperationsSystem.Mouths(em, tunnels);
            // Two-deck tunnels (#1679): each carriageway on its deck, and nothing over the height limit.
            Dictionary<Entity, Core.Underground.DeckLayout> decks = Underground.UndergroundTunnels.DeckLayouts(em);
            // Tram stops standing in the street: the lanes are built round them (issue #1286).
            Dictionary<Entity, List<Core.Transit.StopOnStreet>> stops = Transport.TransportEditor.StopsInStreets(em);
            stopStamp = Transport.TransportEditor.StreetStopStamp(stops, em);
            // Parking lanes drawn stops took (#1403, C9): no car parks there.
            Dictionary<Entity, List<Core.Transit.ParkingTaken>> parkingTaken = Transport.TransportEditor.ParkingTakenBySegment(em);
            stopStamp ^= Transport.TransportEditor.ParkingTakenStamp(parkingTaken, em);
            // Tram tracks buses use along island stops they call at (#1558, C2).
            Dictionary<Entity, List<Core.Transit.BusTrack>> busTracks = Transport.TransportEditor.BusTracksBySegment(em);
            stopStamp ^= Transport.TransportEditor.BusTracksStamp(busTracks, em);
            // The road raised to kerbside tram stops, where cars and buses slow (#1562, C1).
            Dictionary<Entity, List<Core.Transit.RaisedRoad>> raisedRoads = Transport.TransportEditor.RaisedRoadsBySegment(em);
            stopStamp ^= Transport.TransportEditor.RaisedRoadsStamp(raisedRoads, em);
            bool lorryRoutes = AnyLorryRoute(em); // issue #736
            foreach (Entity segment in segmentEntities)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                CrossSection section = WithSpeedPolicy(SegmentCrossSection.Read(em, segment), data); // issue #319
                section = LaneControlEditor.WithAppliedDirections(em, segment, section); // issue #926: reversible lanes run their way now
                if (Underground.UndergroundTunnels.SidewalksClosed(em, segment, section)) section = Core.Underground.TunnelSidewalkRules.Closed(section); // issue #1744: nobody walks through
                section = Underground.UndergroundTunnels.WithOverheadLimit(em, segment, section); // issue #1757: no faster than the tunnel's overhead line allows
                section = BridgeOperations.WithLimit(segment, section); // issue #1765: slowly over a bridge with a limit
                (VehicleMask filterAtStart, VehicleMask filterAtEnd) = ModalFilterEditor.ReadInput(em, segment); // issue #168
                bool works = closed.TryGetValue(segment, out bool[] strips);
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = SegmentKey(em, segment),
                    Start = nodeIndex[data.Start],
                    End = nodeIndex[data.End],
                    Curve = data.Curve,
                    StartTrim = data.StartTrim,
                    EndTrim = data.EndTrim,
                    Sides = em.HasComponent<SegmentSides>(segment) ? em.GetComponentData<SegmentSides>(segment).Sides : (TrafficSides?)null, // #1729
                    Section = works ? ClosedForWorks(section, strips) : section,
                    Built = works && strips != null ? section : null, // issue #1679
                    Mouths = mouths.TryGetValue(segment, out List<Core.Underground.SlowMouth> on) ? on : null, // issue #1679
                    // A tunnelled road: traffic keeps its lane and longer gaps (TunnelRules), the whole segment for now.
                    Tunnel = data.Vertical.Tunnels(),
                    // On the ground, which its curve only comes near (#1329); a landmark's deck is where its curve is.
                    OnSurface = data.Vertical == RoadVerticalMode.FollowTerrain && !em.HasComponent<LandmarkDeck>(segment),
                    // A landmark's deck is the model's own surface: its traffic is drawn at its line (#1746).
                    ModelDeck = em.HasComponent<LandmarkDeck>(segment),
                    // Heavy-traffic bans on the road or its district (issue #167).
                    Lorries = BridgeOperations.BanOn(segment, LorryBanOf(em, segment, section, lorryRoutes)), // and on its bridge (#1765)
                    DangerousGoods = dangerousGoods.TryGetValue(segment, out Core.Underground.TunnelAdr adr) ? adr : Core.Underground.TunnelAdr.Auto,
                    Decks = decks.TryGetValue(segment, out Core.Underground.DeckLayout deck) ? deck : null,
                    Hung = data.Vertical.Elevates() ? RoadNetworkEditor.HungDeckOf(em, segment) : null, // a stress ribbon (#1765)
                    FilterAtStart = filterAtStart,
                    FilterAtEnd = filterAtEnd,
                    // A landmark deck's advisory speed (issue #591).
                    AdvisorySpeed = em.HasComponent<LandmarkDeck>(segment) ? em.GetComponentData<LandmarkDeck>(segment).AdvisorySpeed : 0f,
                    Stops = stops.TryGetValue(segment, out List<Core.Transit.StopOnStreet> standing) ? standing : null, // issue #1286
                    ParkingTaken = parkingTaken.TryGetValue(segment, out List<Core.Transit.ParkingTaken> taken) ? taken : null, // issue #1403
                    BusTracks = busTracks.TryGetValue(segment, out List<Core.Transit.BusTrack> bused) ? bused : null, // issue #1558
                    RaisedRoads = raisedRoads.TryGetValue(segment, out List<Core.Transit.RaisedRoad> raised) ? raised : null, // issue #1562
                });
            }

            // What the player set at junctions, by segment index.
            var segmentIndex = new Dictionary<Entity, int>(segmentEntities.Length);
            for (int i = 0; i < segmentEntities.Length; i++)
            {
                segmentIndex[segmentEntities[i]] = i;
            }

            Dictionary<Entity, List<float2[]>> hatched = RoadPaintRules.Hatched(em); // issue #1406
            for (int i = 0; i < nodeEntities.Length; i++)
            {
                if (hatched != null && hatched.TryGetValue(nodeEntities[i], out List<float2[]> islands)) input.Nodes[i].Hatched = islands;
                input.Nodes[i].Junction = JunctionEditor.ReadInput(em, nodeEntities[i], segmentIndex);
            }

            return input;
        }
    }
}
