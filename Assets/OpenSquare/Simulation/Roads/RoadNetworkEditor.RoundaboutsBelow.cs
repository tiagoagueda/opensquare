using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>A tunnel as it was before a roundabout below ground cut it (#1679): what its undo lays again. Its cross-section travels beside it.</summary>
    public struct RoundaboutCutRoad
    {
        public Bezier3 Curve;
        public RoadVerticalMode Vertical;
        public RoadTunnel Tunnel;

        /// <summary>How its line comes to its mouths, and the works on them with what was paid (#1763).</summary>
        public TunnelRunning Running;
        public RoadBuilt Built;
        public bool Dated;
    }

    // Roundabouts below ground (#1679): a level ring in a cavern or a box of its own (RoundaboutCaverns), on a tunnel
    // that is there or anew at a depth, its tunnels cut at the ring as roads on the ground are.
    public static partial class RoadNetworkEditor
    {
        /// <summary>A tunnel this far off the ring's level, metres, still joins it: its last stretch gets a slope of its own.</summary>
        const float RingLevelReach = 3f;

        /// <summary>A tunnel under the ring whose road lies this far down is clear of its floor, metres; the clash check looks at what lies between.</summary>
        const float ClearUnderRing = 8f;

        /// <summary>How far from the depth asked for a tunnel or junction is still the one meant, metres.</summary>
        const float DepthReach = 8f;

        /// <summary>Ground left between a ring's cavern and any other works, metres: it holds the cavern's roof and walls up.</summary>
        const float GroundRoundCavern = 3f;

        enum RingLevelKind { Joins, Apart, InTheWay }

        static float GroundAt(float3 p) => MapSession.HasMap ? MapSession.Current.HeightAt(p.xz) : 0f;

        static bool InTunnelAt(EntityManager em, Entity segment, float t)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            return UndergroundTunnels.IsInTunnel(em, segment) && s.InTunnelAt(t, GroundAt(s.Curve.Position(t)), UndergroundTunnels.TunnelFrom(em, segment));
        }

        /// <summary>Whether every road at a junction is in its tunnel there: a roundabout on it lies below ground.</summary>
        static bool JunctionInTunnel(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<NodeSegment>(node) || GroundAt(Position(em, node)) - Position(em, node).y < 2f) return false;
            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (arms.Length == 0) return false;
            for (int i = 0; i < arms.Length; i++)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(arms[i].Segment);
                if (!InTunnelAt(em, arms[i].Segment, s.Start == node ? 0f : 1f)) return false;
            }

            return true;
        }

        static bool RingBelow(EntityManager em, StandingRing ring)
        {
            foreach (Entity s in ring.Segments)
            {
                if (!UndergroundTunnels.IsInTunnel(em, s)) return false;
            }

            return ring.Segments.Count > 0;
        }

        static float RingLevel(EntityManager em, StandingRing ring)
        {
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (Entity n in ring.Nodes)
            {
                float y = Position(em, n).y;
                low = math.min(low, y);
                high = math.max(high, y);
            }

            return (low + high) * 0.5f;
        }

        /// <summary>Puts the centre of a ring asked for at a depth: on a tunnels' junction or a tunnel there at about that depth, else anew.</summary>
        static void PlaceBelow(EntityManager em, RoundaboutPlan plan, float3 p, float depth)
        {
            plan.Below = true;
            float wanted = GroundAt(p) - depth;
            Entity node = Entity.Null, road = Entity.Null;
            float bestNode = RoundaboutJunctionSnap, bestRoad = RoadSpec.SnapRadius, share = 0f;
            using var query = em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            var ordered = new List<Entity>(entities);
            ordered.Sort((a, b) => CompareOrder(em, a, b)); // the same choice on every machine (#1017)
            foreach (Entity e in ordered)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                foreach (Entity n in new[] { s.Start, s.End })
                {
                    float3 at = Position(em, n);
                    float d = math.distance(at.xz, p.xz);
                    if (d < bestNode && math.abs(at.y - wanted) <= DepthReach && JunctionInTunnel(em, n)) (node, bestNode) = (n, d);
                }

                float t = s.Curve.ClosestT(p);
                float3 on = s.Curve.Position(t);
                float away = math.distance(on.xz, p.xz);
                if (away < bestRoad && math.abs(on.y - wanted) <= DepthReach && InTunnelAt(em, e, t)) (road, bestRoad, share) = (e, away, t);
            }

            if (node != Entity.Null)
            {
                plan.Junction = node;
                plan.Centre = Position(em, node);
            }
            else if (road != Entity.Null)
            {
                plan.Road = road;
                plan.Centre = em.GetComponentData<RoadSegment>(road).Curve.Position(share);
            }
            else
            {
                plan.Centre = new float3(p.x, wanted, p.z);
            }
        }

        /// <summary>Whether a road near a ring below ground joins it, passes clear over or under it, or is in its way.</summary>
        static RingLevelKind LevelOf(EntityManager em, Entity segment, in RoadSegment data, float3 centre, float reach, RoundaboutCut cut)
        {
            float4 bounds = data.Curve.BoundsXZ();
            if (centre.x < bounds.x - reach || centre.x > bounds.z + reach || centre.z < bounds.y - reach || centre.z > bounds.w + reach) return RingLevelKind.Apart;
            float tunnelFrom = UndergroundTunnels.IsInTunnel(em, segment) ? UndergroundTunnels.TunnelFrom(em, segment) : float.PositiveInfinity;
            float over = RoadEngineering.MinClearance(RoadClass.Arterial) + RoadEngineering.TunnelRoof + 1f;
            int steps = math.clamp((int)math.ceil(data.Length / 2f), 16, 1024);
            bool near = false, joins = true, apart = true;
            for (int k = 0; k <= steps; k++)
            {
                float t = k / (float)steps;
                float3 at = data.Curve.Position(t);
                if (math.distance(at.xz, centre.xz) > reach) continue;
                near = true;
                float off = at.y - centre.y;
                bool inside = data.InTunnelAt(math.saturate(cut.Own(t)), GroundAt(at), tunnelFrom) || cut.Own(t) < 0f || cut.Own(t) > 1f;
                joins &= inside && math.abs(off) <= RingLevelReach;
                apart &= off > over || off < -ClearUnderRing;
            }

            return !near || apart ? RingLevelKind.Apart : joins ? RingLevelKind.Joins : RingLevelKind.InTheWay;
        }

        /// <summary>A ring whose roads have no pavements gets a kerb strip as wide instead: nobody walks through a road tunnel without one.</summary>
        static void WithoutPavement(CrossSection ring)
        {
            for (int i = 0; i < ring.Lanes.Count; i++)
            {
                LaneSpec lane = ring.Lanes[i];
                if (lane.Type == LaneType.Sidewalk) ring.Lanes[i] = new LaneSpec(LaneType.Buffer, LaneDirection.Both, lane.Width, Surface.Concrete);
            }
        }

        /// <summary>The cavern of a ring that is otherwise fine: whether it can stand, what is in its way, the slopes of its tunnels, its price and its days.</summary>
        static void PlanCavern(EntityManager em, RoundaboutPlan plan, List<RoundaboutCut> cuts)
        {
            RingBrief brief = UndergroundTunnels.RingBriefOf(plan.Size, plan.Ring, plan.Centre);
            var joined = new List<Entity>();
            var exempt = new HashSet<long>();
            foreach (RoundaboutCut cut in cuts)
            {
                joined.Add(cut.Segment);
                exempt.Add(UndergroundIndex.OwnerId(em, cut.Segment));
                RoadTunnel how = em.GetComponentData<RoadTunnel>(cut.Segment);
                brief.FromSurface |= how.Method == DigMethod.CutAndCover || how.Method == DigMethod.ImmersedTube;
                UndergroundTunnels.ExemptRingAt(em, cut.Data.Start, exempt);
                UndergroundTunnels.ExemptRingAt(em, cut.Data.End, exempt);

                // The ring is level: the tunnels' last stretches rise or fall to it.
                float limit = TunnelRules.Current.For(UndergroundTunnels.UseOf(cut.Section)).MaxGrade;
                float now = math.abs(cut.Data.Curve.D.y - cut.Data.Curve.A.y) / math.max(1f, cut.Data.Length);
                foreach ((float t0, float t1) in OutsidePieces(cut))
                {
                    float a = t0 <= 0f ? cut.Data.Curve.A.y : plan.Centre.y, b = t1 >= 1f ? cut.Data.Curve.D.y : plan.Centre.y;
                    float grade = math.abs(b - a) / math.max(1f, cut.Data.Curve.Sub(t0, t1).Length());
                    if (grade > math.max(limit, now) + 0.002f) plan.Issue = RoundaboutPlan.Problem.TooSteep;
                }
            }

            if (plan.Replaces != null)
            {
                foreach (Entity s in plan.Replaces.Segments)
                {
                    exempt.Add(UndergroundIndex.OwnerId(em, s));
                    joined.Add(s);
                }
            }

            if (!plan.Valid) return;
            brief.TunnelLength = UndergroundTunnels.JoinedLength(em, joined);
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            RingCavern cavern = RoundaboutCaverns.Plan(brief, GroundModel.Current, (x, z) => map != null ? MapSession.GroundHeight(x, z) : 0f, UndergroundTunnels.WaterAt);
            plan.Cavern = cavern;
            if (cavern.Problem != null)
            {
                plan.Issue = RoundaboutPlan.Problem.Cavern;
                plan.CavernRefusal = cavern.Problem;
                return;
            }

            // What else lies there: lines are moved at a price, anything else stops it.
            var volumes = new List<UndergroundVolume>();
            cavern.Chamber.Volumes(UndergroundKind.Tunnel, -1, volumes);
            float r = cavern.Chamber.OuterRadius;
            float3 c = plan.Centre;
            List<UndergroundVolume> others = UndergroundIndex.CollectNear(em, new float4(c.x - r, c.z - r, c.x + r, c.z + r), RoundaboutSearchHalfWidth);
            others.RemoveAll(v => v.Kind == UndergroundKind.Tunnel && exempt.Contains(v.Owner.Id));
            List<UndergroundVolume> works = others.FindAll(v => v.Kind != UndergroundKind.UtilityLine);
            List<InTheWay> tooClose = SitingCheck.Along(volumes, works, cavern.Chamber.Kind == ChamberKind.Cavern ? GroundRoundCavern : 0f);
            if (tooClose.Count > 0)
            {
                plan.Issue = RoundaboutPlan.Problem.Cavern;
                plan.CavernRefusal = UndergroundTunnels.BlockedText(tooClose[0].Owner);
                plan.CavernBlocking = tooClose;
                return;
            }

            ClashResolution lines = ClashCheck.Resolve(volumes, others.FindAll(v => v.Kind == UndergroundKind.UtilityLine), null, 0f);
            long moved = lines.Clear ? 0 : lines.RelocateCents;

            // Tunnels carried on to a smaller ring: that much more of the same cavern's digging.
            float more = 0f;
            foreach ((Bezier3 curve, float halfWidth) in plan.Extensions) more += curve.Length() * halfWidth * 2f;
            ChamberPrice extra = TunnelJunctions.PriceOf(cavern.Chamber, more, brief.OuterRadius - brief.IslandRadius, cavern.Ground, GroundAt(c) - cavern.Chamber.Floor);
            plan.TunnelCents = cavern.Price.TotalCents + moved + extra.TotalCents;
            plan.TunnelDays = TunnelConstruction.TotalDays(TunnelConstruction.SetupDays(cavern.Method) + cavern.Price.Days + extra.Days);
            plan.UpkeepPerYearCents += cavern.UpkeepPerYearCents;
        }

        /// <summary>How the ring's tunnel is built, for the whole ring; its segments take their parts.</summary>
        static RoadTunnel CavernTunnel(EntityManager em, RoundaboutPlan plan, TerraformContext context)
        {
            TunnelConstructionSystem.Schedule(em, context, plan.TunnelDays, out long start, out int days);
            return new RoadTunnel
            {
                Method = plan.Cavern.Method,
                Layout = TunnelLayout.SingleBore,
                Stretch = true,
                UpkeepPerYearCents = plan.Cavern.UpkeepPerYearCents,
                LoadKw = plan.Cavern.LoadKw,
                EquipmentCents = plan.Cavern.Price.EquipmentCents,
                WorksStartMs = start,
                WorksDays = days,
            };
        }

        static void KeepCutRoads(EntityManager em, RoundaboutPlan plan, List<RoundaboutCut> cuts)
        {
            foreach (RoundaboutCut cut in cuts)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(cut.Segment); // as it lies, not as carried on
                plan.CutRoads.Add(new RoundaboutCutRoad
                {
                    Curve = s.Curve,
                    Vertical = s.Vertical,
                    Tunnel = em.GetComponentData<RoadTunnel>(cut.Segment),
                    Running = TunnelRunning.Of(em, cut.Segment),
                    Dated = em.HasComponent<RoadBuilt>(cut.Segment),
                    Built = em.HasComponent<RoadBuilt>(cut.Segment) ? em.GetComponentData<RoadBuilt>(cut.Segment) : default,
                });
                plan.CutSections.Add(cut.Section);
            }
        }

        /// <summary>
        /// Takes a roundabout below ground away again and lays the tunnels it cut as they were (#1679). False, changing
        /// nothing, when the ring or a tunnel that meets it is no longer as it was built. What was set at the junctions
        /// at the tunnels' far ends for these tunnels alone (lane rules, signal stages) is not put back.
        /// </summary>
        public static bool UndoRoundaboutBelow(EntityManager em, float3 centre, RoundaboutSize size, IReadOnlyList<RoundaboutCutRoad> roads, IReadOnlyList<CrossSection> sections)
        {
            StandingRing ring = RingAt(em, centre);
            if (ring == null || !ring.Whole || !ring.Closed || ring.Size != size || !RingBelow(em, ring) || roads.Count != sections.Count ||
                math.distance(ring.Centre.xz, centre.xz) > 0.5f)
            {
                return false;
            }

            // Every tunnel at the ring must be a piece of one it cut: same cross-section, its far end where that one ended.
            var arms = new List<Entity>();
            foreach (Entity n in ring.Nodes)
            {
                foreach (NodeSegment at in em.GetBuffer<NodeSegment>(n, isReadOnly: true))
                {
                    if (!ring.Segments.Contains(at.Segment) && !arms.Contains(at.Segment)) arms.Add(at.Segment);
                }
            }

            arms.Sort((a, b) => CompareOrder(em, a, b));
            var pieces = new Entity[roads.Count];
            float middle = ring.Radius;
            int expected = 0;
            for (int i = 0; i < roads.Count; i++)
            {
                if (math.distance(roads[i].Curve.A.xz, centre.xz) > middle) expected++;
                if (math.distance(roads[i].Curve.D.xz, centre.xz) > middle) expected++;
            }

            if (arms.Count != expected) return false;
            foreach (Entity arm in arms)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(arm);
                float3 far = ring.Nodes.Contains(s.Start) ? s.Curve.D : s.Curve.A;
                CrossSection section = SegmentCrossSection.Read(em, arm);
                int of = -1;
                for (int i = 0; i < roads.Count && of < 0; i++)
                {
                    if ((math.distance(far, roads[i].Curve.A) < 0.5f || math.distance(far, roads[i].Curve.D) < 0.5f) && section.Id == sections[i].Id &&
                        section.Lanes.Count == sections[i].Lanes.Count) of = i;
                }

                if (of < 0) return false;
                // Works begun or ended at its mouth since: laying it as it was would undo them, and what was paid for them.
                bool farEnd = !ring.Nodes.Contains(s.End);
                if (!TunnelRunning.Of(em, arm).SameEnd(farEnd, roads[of].Running, math.distance(far, roads[of].Curve.D) < 0.5f)) return false;
                pieces[of] = arm;
            }

            var touched = new HashSet<Entity>();
            var whole = new List<Entity>();
            for (int i = 0; i < roads.Count; i++)
            {
                RoundaboutCutRoad road = roads[i];
                Entity start = NodeAt(em, road.Curve.A, touched), end = NodeAt(em, road.Curve.D, touched);
                Entity laid = CreateSegment(em, start, end, road.Curve, sections[i], road.Vertical);
                em.AddComponentData(laid, road.Tunnel);
                TunnelRunning.Put(em, laid, road.Running);
                if (road.Dated) em.SetComponentData(laid, road.Built);
                else if (em.HasComponent<RoadBuilt>(laid)) em.RemoveComponent<RoadBuilt>(laid);
                if (pieces[i] != Entity.Null) StreetNameEditor.Carry(em, StreetNameEditor.Get(em, pieces[i]), StreetEditor.StreetOf(em, pieces[i]), laid);
                whole.Add(laid);
            }

            foreach (Entity arm in arms) RemoveSegment(em, arm, touched, removeOrphanNodes: true);
            RemoveOldRing(em, ring, touched);
            Commit(em, touched);
            return true;
        }

        /// <summary>The node at a point in space, its level included, or a new one.</summary>
        static Entity NodeAt(EntityManager em, float3 at, HashSet<Entity> touched)
        {
            Entity found = Entity.Null;
            using var query = em.CreateEntityQuery(typeof(RoadNode));
            using NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp);
            foreach (Entity n in nodes)
            {
                if (math.distance(Position(em, n), at) < 0.05f && (found == Entity.Null || CompareOrder(em, n, found) < 0)) found = n;
            }

            if (found == Entity.Null) found = CreateNode(em, at);
            touched.Add(found);
            return found;
        }
    }
}
