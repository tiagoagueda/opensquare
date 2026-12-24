using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Surfaces
{
    /// <summary>
    /// The roads and junctions of the world as the surface layer sees them
    /// (<see cref="SurfaceFrame"/>). Filled again only when the roads changed, as the paint
    /// tool asks for it every frame. Tracks are left out: what is painted there lies on the
    /// ground. So are stairs, whose steps no paint follows, and roads in tunnels, which are not under the pointer.
    /// </summary>
    public static class SurfaceRoads
    {
        static SurfaceFrame s_Frame;
        static readonly System.Collections.Generic.Dictionary<ulong, Entity> s_Entities = new System.Collections.Generic.Dictionary<ulong, Entity>();
        static World s_World;
        static uint s_Version;
        static object s_Map;

        /// <summary>The roads as they are now.</summary>
        public static SurfaceFrame Frame(EntityManager em)
        {
            uint version = Version(em);
            if (s_Frame == null || s_World != em.World || s_Version != version || !ReferenceEquals(s_Map, MapSession.Current))
            {
                s_Frame = Fill(em);
                s_World = em.World;
                s_Version = version;
                s_Map = MapSession.Current;
            }

            return s_Frame;
        }

        /// <summary>The road segment or junction with this persistent id, of those in the frame; Null when there is none (#1406).</summary>
        public static Entity EntityOf(EntityManager em, ulong id)
        {
            Frame(em);
            if (!s_Entities.TryGetValue(id, out Entity there)) return Entity.Null;
            if (em.Exists(there)) return there;
            s_Frame = null; // another city loaded into this world, at the same version of its roads
            Frame(em);
            return s_Entities.TryGetValue(id, out there) && em.Exists(there) ? there : Entity.Null;
        }

        /// <summary>The roads' version (<see cref="RoadNetwork"/>): what a frame is good for.</summary>
        public static uint Version(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNetwork>());
            return q.TryGetSingleton(out RoadNetwork network) ? network.Version : 0u;
        }

        static SurfaceFrame Fill(EntityManager em)
        {
            var frame = new SurfaceFrame(MapSession.GroundHeight);
            s_Entities.Clear();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            {
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
                for (int i = 0; i < entities.Length; i++)
                {
                    CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                    if (section == null || section.Network != TrackNetwork.Road || section.IsStairs || InTunnel(em, entities[i], segments[i])) continue;
                    ulong id = PersistentIds.Of(em, entities[i]);
                    if (id == 0) continue;
                    s_Entities[id] = entities[i];
                    frame.AddSegment(id, segments[i].Curve, section.HalfWidth, !segments[i].Vertical.Elevates(), Bias(section), section.CarriagewayEdges());
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>()))
            {
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                using NativeArray<RoadNode> nodes = query.ToComponentDataArray<RoadNode>(Allocator.Temp);
                for (int i = 0; i < entities.Length; i++)
                {
                    if (!em.HasBuffer<NodeSegment>(entities[i])) continue;
                    DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(entities[i], isReadOnly: true);
                    if (arms.Length < 2) continue;
                    float radius = 0f, lift = 0f;
                    bool deck = false, track = false;
                    for (int k = 0; k < arms.Length; k++)
                    {
                        Entity arm = arms[k].Segment;
                        if (!em.HasComponent<RoadSegment>(arm)) continue;
                        CrossSection section = SegmentCrossSection.Read(em, arm);
                        if (section == null) continue;
                        if (section.Network != TrackNetwork.Road)
                        {
                            track = true;
                            continue;
                        }

                        RoadSegment s = em.GetComponentData<RoadSegment>(arm);
                        radius = math.max(radius, s.Start == entities[i] ? s.StartTrim : s.EndTrim);
                        lift = math.max(lift, Bias(section));
                        deck |= s.Vertical.Elevates();
                    }

                    if (radius <= 0f) continue; // a road that only bends or ends here: its segments cover it
                    float3 at = nodes[i].Position;
                    bool inTheAir = RoadGroundContact.JunctionInTheAir(deck, at.y, MapSession.GroundHeight(at.x, at.z));
                    ulong id = PersistentIds.Of(em, entities[i]);
                    if (id != 0) s_Entities[id] = entities[i];
                    if (id != 0) frame.AddNode(id, at, radius, !inTheAir, track ? 0f : lift);
                }
            }

            return frame;
        }

        static bool InTunnel(EntityManager em, Entity e, in RoadSegment s)
        {
            if (!s.Vertical.Tunnels()) return false;
            float3 middle = s.Curve.Position(0.5f);
            return s.InTunnelAt(0.5f, MapSession.GroundHeight(middle.x, middle.z), UndergroundTunnels.TunnelFrom(em, e));
        }

        /// <summary>How far the road's mesh is raised by its rank, as the road meshes work it out.</summary>
        static float Bias(CrossSection section)
        {
            int lanes = section.Count(LaneType.Driving, LaneDirection.Forward) + section.Count(LaneType.Driving, LaneDirection.Backward);
            return RoadSurfaceOrder.Bias(RoadSurfaceOrder.Rank(section.Class, lanes, section.Link));
        }
    }
}
