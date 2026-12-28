using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    // Junctions of a kind of their own below ground (#1679): roundabouts, slip roads' lines, crossovers between bores.
    public static partial class UndergroundTunnels
    {
        /// <summary>Whether a segment is part of a roundabout's ring in a tunnel.</summary>
        public static bool IsRingBelow(EntityManager em, Entity segment) =>
            IsInTunnel(em, segment) && RoundaboutDesign.IsRing(SegmentCrossSection.Read(em, segment));

        /// <summary>
        /// The cavern or box of the roundabout a node belongs to, and its owner in the underground index (the lowest
        /// persistent id of its ring). False for any other node, and for a ring that lies on no circle any more.
        /// </summary>
        public static bool RingChamberAt(EntityManager em, Entity node, out JunctionChamber chamber, out long owner)
        {
            chamber = default;
            owner = 0;
            if (!em.HasBuffer<NodeSegment>(node))
            {
                return false;
            }

            Entity first = Entity.Null;
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            for (int i = 0; i < buffer.Length && first == Entity.Null; i++)
            {
                if (IsRingBelow(em, buffer[i].Segment)) first = buffer[i].Segment;
            }

            if (first == Entity.Null)
            {
                return false;
            }

            RoadNetworkEditor.StandingRing ring = RoadNetworkEditor.RingOf(em, first);
            if (!ring.Whole)
            {
                return false;
            }

            owner = long.MaxValue;
            foreach (Entity s in ring.Segments) owner = math.min(owner, UndergroundIndex.OwnerId(em, s));
            float3 centre = ring.Centre;
            centre.y = em.GetComponentData<RoadNode>(node).Position.y;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(first);
            bool box = how.Method == DigMethod.CutAndCover;
            chamber = RoundaboutCaverns.Shape(RingBriefOf(ring.Size, ring.Section, centre, how.Dug.Rule), box ? ChamberKind.Box : ChamberKind.Cavern);
            return true;
        }

        /// <summary>
        /// What a roundabout's cavern is planned from, but for the tunnels round it. <paramref name="rule"/>: the
        /// rules one that stands from an older save was dug by (#1744).
        /// </summary>
        public static RingBrief RingBriefOf(RoundaboutSize size, CrossSection section, float3 centre, TunnelDugRule rule = TunnelDugRule.Today)
        {
            RoundaboutSpec spec = RoundaboutDesign.Spec(size);
            RoadTunnelNeeds needs = NeedsOf(section, rule: rule);
            needs.JetFans = true;   // room for them always, so it does not grow with the tunnels round it
            TunnelSection box = TunnelProfiles.Road(needs, TunnelShape.Box, TunnelLayout.SingleBore, 0f, DigClass.Soil);
            return new RingBrief
            {
                Centre = new Vector3(centre.x, centre.y, centre.z),
                IslandRadius = spec.IslandRadius,
                OuterRadius = spec.OuterRadius,
                Height = box.OuterHeight,
                CentreAbove = box.CentreAbove,
                RingLength = 2f * math.PI * spec.CentreRadius,
                MinCover = RoadEngineering.TunnelMinCover,
            };
        }

        /// <summary>The ring's cavern as a chamber at one of its nodes: the arms are the tunnels that meet it there, each starting at its outer wall.</summary>
        static JunctionChamber ArmsOfRing(EntityManager em, Entity node, TerrainMap map, JunctionChamber ring, List<Entity> arms)
        {
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            var others = new List<Entity>();
            for (int i = 0; i < buffer.Length; i++)
            {
                if (IsTunnel(em, buffer[i].Segment) && !IsRingBelow(em, buffer[i].Segment)) others.Add(buffer[i].Segment);
            }

            others.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            float2 at = em.GetComponentData<RoadNode>(node).Position.xz;
            var reach = new List<float>();
            foreach (Entity e in others)
            {
                if (!ArmOf(em, e, node, map, out ChamberArm arm)) continue;
                arms?.Add(e);
                // Just inside the wall, so no gap shows between the two.
                reach.Add(math.min(arm.MaxReach, math.max(0f, ChamberOutlines.RingReach(ring, new Vector2(at.x, at.y), arm.Direction) - 0.3f)));
            }

            ring.Reach = reach.ToArray();
            return ring;
        }

        /// <summary>The arms of a node as its chamber sees them, in the order of <see cref="ChamberAt"/>'s arms, for the pictures (<see cref="ChamberOutlines"/>).</summary>
        public static List<ChamberArm> ArmShapes(EntityManager em, Entity node, TerrainMap map, IReadOnlyList<Entity> arms)
        {
            var shapes = new List<ChamberArm>(arms.Count);
            foreach (Entity e in arms)
            {
                shapes.Add(ArmOf(em, e, node, map, out ChamberArm arm) ? arm : default);
            }

            return shapes;
        }

        /// <summary>The openings of every tunnel that meets the roundabout at <paramref name="node"/>, all round its ring.</summary>
        public static List<ChamberOpening> RingOpenings(EntityManager em, Entity node, TerrainMap map)
        {
            var openings = new List<ChamberOpening>();
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            Entity first = Entity.Null;
            for (int i = 0; i < buffer.Length && first == Entity.Null; i++)
            {
                if (IsRingBelow(em, buffer[i].Segment)) first = buffer[i].Segment;
            }

            if (first == Entity.Null) return openings;
            var nodes = new List<Entity>(RoadNetworkEditor.RingOf(em, first).Nodes);
            nodes.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            var arms = new List<Entity>();
            foreach (Entity n in nodes)
            {
                JunctionChamber ring = ChamberAt(em, n, map, arms);
                if (!ring.IsRing) continue;
                float3 at = em.GetComponentData<RoadNode>(n).Position;
                foreach (ChamberArm arm in ArmShapes(em, n, map, arms)) openings.Add(ChamberOutlines.RingOpening(ring, new Vector2(at.x, at.z), arm, at.y));
            }

            return openings;
        }

        /// <summary>The cavern of a crossover between the bores of one railway tunnel at a node where it runs straight on; none without one, or in one bore.</summary>
        static JunctionChamber CrossoverChamberAt(EntityManager em, Entity node, float3 at, List<(long id, Entity e)> keyed, List<ChamberArm> shapes, TerrainMap map)
        {
            if (!TunnelLine.CrossoverAt(em, node, out _, out _) || keyed.Count != 2)
            {
                return default;
            }

            float half = 0f, room = math.min(shapes[0].MaxReach, shapes[1].MaxReach);
            foreach ((long id, Entity e) in keyed) half = math.max(half, RoadNetworkEditor.CrossoverRoomAt(em, node, e));
            return TunnelCrossovers.Chamber(new Vector3(at.x, at.y, at.z), shapes[0].Direction, half * 2f, BoresAt(em, keyed[0].e), shapes[0].FromSurface || shapes[1].FromSurface, room);
        }

        /// <summary>
        /// The bores of a tunnel stretch, sized as the underground index sizes them: the ones that stand where they
        /// were dug for more than its lanes or tracks need now (<see cref="RoadTunnel.Dug"/>, #1758), so that a
        /// crossover's cavern is planned, priced and drawn round the bores it joins.
        /// </summary>
        public static TunnelSection BoresAt(EntityManager em, Entity segment)
        {
            RoadTunnel how = em.HasComponent<RoadTunnel>(segment)
                ? em.GetComponentData<RoadTunnel>(segment)
                : new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.Auto };
            CrossSection section = SegmentCrossSection.Read(em, segment);
            TunnelSection needed = SectionOf(section, how.Method, how.Layout, em.GetComponentData<RoadSegment>(segment).Length, DigClass.Soil,
                overhead: how.OverheadBore, rule: how.Dug.Rule, wide: WideOf(section, how.Fittings));
            return TunnelLaneChanges.Cover(how.Dug, needed);
        }

        /// <summary>A tunnel that joins a roundabout's ring may run into its cavern: its owner is left out of the clashes.</summary>
        public static void ExemptRingAt(EntityManager em, Entity node, HashSet<long> exempt)
        {
            if (RingChamberAt(em, node, out _, out long owner)) exempt.Add(owner);
        }

        public static void ExemptRing(EntityManager em, Entity segment, HashSet<long> exempt)
        {
            if (IsRingBelow(em, segment)) ExemptRingAt(em, em.GetComponentData<RoadSegment>(segment).Start, exempt);
        }

        /// <summary>Metres of tunnel joined end to end with a segment, counted up to about <paramref name="most"/>.</summary>
        public static float JoinedLength(EntityManager em, IEnumerable<Entity> from, float most = 5000f)
        {
            float length = 0f;
            var seen = new HashSet<Entity>();
            var open = new Queue<Entity>();
            foreach (Entity e in from)
            {
                if (IsInTunnel(em, e) && seen.Add(e)) open.Enqueue(e);
            }

            while (open.Count > 0 && length < most)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(open.Dequeue());
                length += s.Length;
                foreach (Entity node in new[] { s.Start, s.End })
                {
                    if (!em.HasBuffer<NodeSegment>(node)) continue;
                    DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
                    for (int i = 0; i < arms.Length; i++)
                    {
                        if (IsInTunnel(em, arms[i].Segment) && seen.Add(arms[i].Segment)) open.Enqueue(arms[i].Segment);
                    }
                }
            }

            return length;
        }

        /// <summary>
        /// The middle line of a built tunnel from <paramref name="at"/> on, read from its bores in the index: the pieces of
        /// the same bore as <paramref name="v"/>, moved onto the tunnel's middle, as far as they run on that way.
        /// </summary>
        static Vector2[] PathOf(IReadOnlyList<UndergroundVolume> existing, in UndergroundVolume v, Vector2 at, Vector2 direction, float2 offset)
        {
            var points = new List<(float d, Vector2 p)>();
            var shift = new Vector2(offset.x, offset.y);
            foreach (UndergroundVolume o in existing)
            {
                if (o.Kind != UndergroundKind.Tunnel || o.Owner.Id != v.Owner.Id || o.Owner.Detail != v.Owner.Detail) continue;
                foreach (Vector3 end in new[] { o.A, o.B })
                {
                    Vector2 p = new Vector2(end.X, end.Z) - shift;
                    float d = (p - at).Length();
                    if (d >= 1f && d <= TunnelJunctions.LongestFlare && Vector2.Dot(p - at, direction) > 0.7f * d) points.Add((d, p));
                }
            }

            points.Sort((x, y) => x.d.CompareTo(y.d));
            var path = new List<Vector2> { at };
            foreach ((float d, Vector2 p) in points)
            {
                if ((p - path[path.Count - 1]).LengthSquared() > 0.25f) path.Add(p);
            }

            return path.Count > 1 ? path.ToArray() : null;
        }
    }
}
