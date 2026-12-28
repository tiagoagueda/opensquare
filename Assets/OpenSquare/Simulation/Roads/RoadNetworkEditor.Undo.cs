using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What the undo of a road needs of the network (#1604): every piece the road is in by now, and a road it split joined again.</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>A piece of a road lies on the road's line this near, metres: splits keep the line, so only rounding parts them.</summary>
        const float OnLine = 0.1f;

        /// <summary>The cosine of the most a piece may turn from the line it is part of: a road across it is none of it.</summary>
        const float AlongLine = 0.98f;

        /// <summary>A road this far over or under a line is another one, metres.</summary>
        const float OtherLevel = 10f;

        /// <summary>Two roads join again when they are this near the halves of one, metres.</summary>
        const float JoinTolerance = 0.05f;

        /// <summary>
        /// The segments built at <paramref name="builtMs"/> that lie along one of <paramref name="lines"/>, whole or in the
        /// pieces later crossings cut them into, however short (#1604); in the order every machine agrees on. A road that only
        /// crosses or touches a line is not among them, though it has the same stamp: all that is built in a pause has.
        /// </summary>
        public static List<Entity> PiecesOf(EntityManager em, IReadOnlyList<Bezier3> lines, long builtMs)
        {
            var found = new List<Entity>();
            if (lines == null || lines.Count == 0) return found;
            var then = new List<(Entity Segment, Bezier3 Curve, float4 Box)>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBuilt>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            using (NativeArray<RoadBuilt> built = query.ToComponentDataArray<RoadBuilt>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    if (built[i].CalendarMs == builtMs) then.Add((entities[i], segments[i].Curve, segments[i].Curve.BoundsXZ()));
                }
            }

            var seen = new HashSet<Entity>();
            var along = new List<(Entity Segment, float From, float To, float Gap)>();
            foreach (Bezier3 line in lines)
            {
                along.Clear();
                float4 box = line.BoundsXZ();
                foreach ((Entity segment, Bezier3 curve, float4 its) in then)
                {
                    if (its.x > box.z + OnLine || its.z < box.x - OnLine || its.y > box.w + OnLine || its.w < box.y - OnLine) continue;
                    if (LiesAlong(line, curve, out float from, out float to, out float gap) && gap <= OtherLevel) along.Add((segment, from, to, gap));
                }

                foreach ((Entity segment, float from, float to, float gap) in along)
                {
                    // Of two roads over each other along the line, the one at its height.
                    float middle = (from + to) * 0.5f;
                    if (along.Exists(o => o.Segment != segment && o.From < middle && o.To > middle && o.Gap + 0.5f < gap)) continue;
                    if (seen.Add(segment)) found.Add(segment);
                }
            }

            found.Sort((a, b) => CompareOrder(em, a, b));
            return found;
        }

        /// <summary>Whether <paramref name="piece"/> is a part of <paramref name="line"/> on the map: which part, and how far over or under it.</summary>
        static bool LiesAlong(in Bezier3 line, in Bezier3 piece, out float from, out float to, out float gap)
        {
            from = 1f;
            to = 0f;
            gap = 0f;
            for (int i = 1; i <= 3; i++)
            {
                float3 p = piece.Position(i * 0.25f);
                float t = line.ClosestT(p, 64);
                float3 on = line.Position(t);
                if (Bezier3.DistanceSqXZ(on, p) > OnLine * OnLine) return false;
                from = math.min(from, t);
                to = math.max(to, t);
                if (i != 2) continue;
                if (math.abs(math.dot(line.Direction(t), piece.Direction(0.5f))) < AlongLine) return false;
                gap = math.abs(on.y - p.y);
            }

            return true;
        }

        /// <summary>
        /// Joins the two roads that meet at <paramref name="node"/> into the one they were before it split them (#1604), for the
        /// undo of the road that did. False, with nothing changed, when something needs the node or tells the two apart: another
        /// road, a junction setting, a utility point, a stop drawn on the road, platform or loading place on either, a
        /// tunnel or walls, another cross-section, street, height, lorry rule or price paid.
        /// </summary>
        public static bool JoinAgain(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasComponent<RoadNode>(node) || !Plain(em, node, s_PlainNode)) return false;
            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (arms.Length != 2) return false;
            Entity first = arms[0].Segment, second = arms[1].Segment;
            if (first == second) return false;
            if (em.GetComponentData<RoadSegment>(first).End != node) (first, second) = (second, first);
            RoadSegment a = em.GetComponentData<RoadSegment>(first), b = em.GetComponentData<RoadSegment>(second);
            if (a.End != node || b.Start != node || a.Start == b.End || a.Start == node || b.End == node) return false;
            if (!Alike(em, first, a, second, b) || Used(em, node, first, second) || !WholeOf(a, b, out Bezier3 whole)) return false;

            CrossSection section = SegmentCrossSection.Read(em, first);
            bool dated = em.HasComponent<RoadBuilt>(first), underWorks = em.HasComponent<RoadWorks>(first);
            RoadBuilt built = dated ? em.GetComponentData<RoadBuilt>(first) : default;
            RoadWorks works = underWorks ? em.GetComponentData<RoadWorks>(first) : default;
            LorryBan lorries = LorriesOn(em, first);
            Core.Setup.TrafficSides sides = SegmentSides.Of(em, first);   // #1729
            string name = StreetNameEditor.Get(em, first);
            uint street = StreetEditor.StreetOf(em, first);
            bool carried = em.HasComponent<SharedStructure>(first);
            SharedStructure share = carried ? em.GetComponentData<SharedStructure>(first) : default;
            Bezier3.TryJoin(a.Curve, b.Curve, JoinTolerance, out _, out float joint);
            List<RoadBridgeSpan> spans = JoinSpans(ReadBridgeSpans(em, first), ReadBridgeSpans(em, second), joint, a.Length + b.Length); // #1765
            List<RoadBridgePier> piers = spans == null ? null : JoinPiers(KeptBridges.PiersOf(em, first), KeptBridges.PiersOf(em, second), joint, spans);

            RelaidJunctions junctions = RelaidJunctions.Of(em, new[] { first, second });   // the junctions at the far ends keep what was set there
            var touched = new HashSet<Entity>();
            RemoveSegment(em, first, touched, removeOrphanNodes: false);
            RemoveSegment(em, second, touched, removeOrphanNodes: false);
            touched.Remove(node);
            if (Indexed(em)) Unindex(s_NodeGrid, s_NodeOf, node);
            em.DestroyEntity(node);

            Entity joined = CreateSegment(em, a.Start, b.End, whole, section, a.Vertical);
            if (dated) em.AddComponentData(joined, built);   // as old as it was, and paid for as it was
            else if (em.HasComponent<RoadBuilt>(joined)) em.RemoveComponent<RoadBuilt>(joined);
            if (underWorks) em.AddComponentData(joined, works);
            JoinBridges(em, first, second, joined, spans, piers);
            if (carried) em.AddComponentData(joined, share);
            SegmentSides.Set(em, joined, sides);
            StreetNameEditor.Carry(em, name, street, joined);
            if (lorries != LorryBan.None) MapSession.Current.LorryBans.SetRoad(LaneNetworkSystem.SegmentKey(em, joined), lorries);
            Commit(em, touched);
            junctions.Laid(first, new[] { joined });
            junctions.Laid(second, new[] { joined });
            junctions.GiveBack(em);
            return true;
        }

        /// <summary>All a junction has where nobody set anything.</summary>
        static readonly HashSet<Type> s_PlainNode = new HashSet<Type> { typeof(RoadNode), typeof(NodeSegment), typeof(JunctionOutline), typeof(PersistentId) };

        /// <summary>All a piece of road may have for it to be joined with another.</summary>
        static readonly HashSet<Type> s_PlainRoad = new HashSet<Type>
        {
            typeof(RoadSegment), typeof(PersistentId), typeof(RoadBuilt), typeof(RoadCrossSectionInfo), typeof(SegmentLane), typeof(Core.Networks.SegmentUndergroundModule),
            typeof(RoadStreet), typeof(RoadName), typeof(RoadWorks), typeof(RoadBridgeSpan), typeof(RoadBridgePier), typeof(LaneControlEntry), typeof(SegmentSides), typeof(SharedStructure),
        };

        /// <summary>Whether an entity has nothing of the game's beyond <paramref name="plain"/>: a kind of thing nobody thought of here keeps the road split.</summary>
        static bool Plain(EntityManager em, Entity e, HashSet<Type> plain)
        {
            using NativeArray<ComponentType> types = em.GetComponentTypes(e, Allocator.Temp);
            foreach (ComponentType c in types)
            {
                Type type = c.GetManagedType();
                if (type?.Namespace != null && type.Namespace.StartsWith("OpenSquare", StringComparison.Ordinal) && !plain.Contains(type)) return false;
            }

            return true;
        }

        /// <summary>Whether two pieces are still one road but for the node between them.</summary>
        static bool Alike(EntityManager em, Entity first, in RoadSegment a, Entity second, in RoadSegment b)
        {
            if (!Plain(em, first, s_PlainRoad) || !Plain(em, second, s_PlainRoad) || a.Vertical != b.Vertical) return false;
            var water = OpenSquare.Simulation.Utilities.WaterworksSession.Current;
            foreach (Entity e in new[] { first, second })
            {
                if (em.HasBuffer<LaneControlEntry>(e) && em.GetBuffer<LaneControlEntry>(e, isReadOnly: true).Length > 0) return false;
                if (water != null && (water.IsWalledRoad(RoadId(em, e)) || water.RoadWallsOf(RoadId(em, e)).Count > 0)) return false;
            }

            return SameOn<RoadCrossSectionInfo>(em, first, second) && SameOn<RoadBuilt>(em, first, second) && SameOn<RoadWorks>(em, first, second) && SameOn<SharedStructure>(em, first, second)
                && SegmentSides.Of(em, first).Equals(SegmentSides.Of(em, second))
                && LaneDraft.Same(SegmentCrossSection.Read(em, first), SegmentCrossSection.Read(em, second))
                && StreetEditor.StreetOf(em, first) == StreetEditor.StreetOf(em, second) && StreetNameEditor.Get(em, first) == StreetNameEditor.Get(em, second)
                && LorriesOn(em, first) == LorriesOn(em, second);
        }

        static bool SameOn<T>(EntityManager em, Entity a, Entity b) where T : unmanaged, IComponentData =>
            em.HasComponent<T>(a) == em.HasComponent<T>(b) && (!em.HasComponent<T>(a) || em.GetComponentData<T>(a).Equals(em.GetComponentData<T>(b)));

        static LorryBan LorriesOn(EntityManager em, Entity segment) =>
            MapSession.HasMap ? MapSession.Current.LorryBans.OfRoad(LaneNetworkSystem.SegmentKey(em, segment)) : LorryBan.None;

        /// <summary>Whether something that names its road or junction stands at the node or on either piece.</summary>
        static bool Used(EntityManager em, Entity node, Entity first, Entity second)
        {
            foreach (Entity e in new[] { first, second })
            {
                var places = new List<Entity>();
                Freight.FreightQueries.PlacesOn(em, e, places);
                if (places.Count > 0 || Stations.StationQueries.PlatformsOn(em, e).Count > 0 || Transport.TransportEditor.StreetStopsOn(em, e).Count > 0) return true;
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityPoint>()))
            using (NativeArray<UtilityPoint> points = query.ToComponentDataArray<UtilityPoint>(Allocator.Temp))
            {
                foreach (UtilityPoint p in points)
                {
                    if (p.RoadNode == node) return true;
                }
            }

            return false;
        }

        /// <summary>The line of the road two pieces were, or false when they do not make one line at one height.</summary>
        static bool WholeOf(in RoadSegment a, in RoadSegment b, out Bezier3 whole)
        {
            if (!Bezier3.TryJoin(a.Curve, b.Curve, JoinTolerance, out whole, out float t)) return false;
            whole.Split(t, out Bezier3 left, out Bezier3 right);
            float4 off = math.abs(new float4(left.C.y - a.Curve.C.y, left.D.y - a.Curve.D.y, right.B.y - b.Curve.B.y, right.C.y - b.Curve.C.y));
            if (math.cmax(off) <= JoinTolerance && math.abs(left.B.y - a.Curve.B.y) <= JoinTolerance) return true;

            // The pieces of a road on the ground were each fitted to it as they were split: so is the whole.
            if (a.Vertical != RoadVerticalMode.FollowTerrain || !MapSession.HasMap || MapSession.Current.IsWater(a.Curve.D.xz)) return false;
            whole = FitToGround(whole);
            return true;
        }
    }
}
