using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What building a crossover in a railway tunnel would do (#1679), changing nothing.</summary>
    public sealed class TunnelCrossoverPlan
    {
        /// <summary>Why it cannot be built, an English text marked for translation; null when it can.</summary>
        public string Problem;

        /// <summary>The tunnel's segment and where on it; or the node the crossover goes on.</summary>
        public Entity Segment, Node;
        public float T;
        public float3 At;

        /// <summary>The tunnel's cross-section.</summary>
        public CrossSection Section;

        /// <summary>The scissors crossover's length along the track, metres.</summary>
        public float Length;

        /// <summary>The cavern or box between the bores; none for two tracks in one bore.</summary>
        public JunctionChamber Chamber;
        public ChamberPrice Cavern;

        /// <summary>The four switches with their machines, cents.</summary>
        public long SwitchCents;
        public long TotalCents => SwitchCents + Cavern.TotalCents;

        /// <summary>Days both tracks are closed for the works.</summary>
        public int Days;

        public bool Valid => Problem == null;
    }

    // Crossovers between the tracks of a railway tunnel (#1679), in a cavern of their own where the tracks run in
    // two bores, as in the Channel Tunnel: laid as lane rules, like the ones that come with an imported railway (#1116).
    public static partial class RoadNetworkEditor
    {
        /// <summary>How far from the tunnel's middle a crossover may be asked for, metres.</summary>
        const float CrossoverReach = 30f;

        /// <summary>Track left between a crossover and the next junction or entrance, metres (estimate).</summary>
        const float CrossoverClear = 10f;

        /// <summary>Works on the switches themselves, days (estimate).</summary>
        const int CrossoverTrackDays = 14;

        /// <summary>Plans a scissors crossover in the railway tunnel nearest a point of the map.</summary>
        public static TunnelCrossoverPlan PlanTunnelCrossover(EntityManager em, float3 p)
        {
            var plan = new TunnelCrossoverPlan { At = p };
            float best = CrossoverReach;
            using (var query = em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                var ordered = new List<Entity>(entities);
                ordered.Sort((a, b) => CompareOrder(em, a, b)); // the same choice on every machine (#1017)
                foreach (Entity e in ordered)
                {
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    float t = s.Curve.ClosestT(p);
                    float d = math.distance(s.Curve.Position(t).xz, p.xz);
                    if (d >= best || !InTunnelAt(em, e, t)) continue;
                    CrossSection section = SegmentCrossSection.Read(em, e);
                    if (section.Network != TrackNetwork.Rail || LeastTrackStep(section) <= 0f) continue;
                    (best, plan.Segment, plan.T, plan.Section) = (d, e, t, section);
                }
            }

            if (plan.Segment == Entity.Null)
            {
                // TRANSLATORS: why a railway crossover cannot be built here
                plan.Problem = Translations.Mark("There is no railway tunnel with two tracks here.");
                return plan;
            }

            RoadSegment tunnel = em.GetComponentData<RoadSegment>(plan.Segment);
            RoadTunnel how = em.GetComponentData<RoadTunnel>(plan.Segment);
            RailCrossSection rail = RailSections.RailOf(plan.Section);
            float radius = TrackJunctionRoom.SwitchRadiusOf(em, plan.Segment);
            byte size = rail == null ? (byte)0 : RailSwitches.ForLine(rail.Kind, plan.Section.SpeedLimit);
            plan.Length = RailSwitches.CrossoverLength(LeastTrackStep(plan.Section), radius);
            if (rail == null || size == 0 || plan.Length <= 0f)
            {
                // TRANSLATORS: why a railway crossover cannot be built here
                plan.Problem = Translations.Mark("This kind of track has no crossovers.");
                return plan;
            }

            // At a node where the line runs straight on, near enough, it goes there; else it cuts the segment.
            TunnelSection bores = UndergroundTunnels.BoresAt(em, plan.Segment);
            float half = plan.Length * 0.5f + (bores.Bores > 1 ? TunnelCrossovers.CavernEnd : 0f) + CrossoverClear;
            float along = tunnel.Curve.Sub(0f, plan.T).Length(), left = tunnel.Length - along;
            float before = along, beyond = left;
            if (math.min(along, left) < half)
            {
                Entity node = along <= left ? tunnel.Start : tunnel.End;
                if (StraightOn(em, node, plan.Segment, out Entity other))
                {
                    plan.Node = node;
                    before = tunnel.Length;
                    beyond = em.GetComponentData<RoadSegment>(other).Length;
                }
            }

            plan.At = plan.Node != Entity.Null ? Position(em, plan.Node) : tunnel.Curve.Position(plan.T);
            if (plan.Node != Entity.Null && TunnelLine.CrossoverAt(em, plan.Node, out _, out _))
            {
                // TRANSLATORS: why a railway crossover cannot be built here
                plan.Problem = Translations.Mark("There is a crossover here already.");
                return plan;
            }

            if (math.min(before, beyond) < half)
            {
                // TRANSLATORS: why a railway crossover cannot be built here
                plan.Problem = Translations.Mark("There is too little straight track here for a crossover.");
                return plan;
            }

            float share = plan.Length * 0.5f / tunnel.Length;
            float at = plan.Node == Entity.Null ? plan.T : plan.Node == tunnel.Start ? 0f : 1f;
            float3 from = math.normalizesafe(tunnel.Curve.Direction(math.saturate(at - share))), to = math.normalizesafe(tunnel.Curve.Direction(math.saturate(at + share)));
            float turn = math.acos(math.clamp(math.dot(math.normalizesafe(from.xz), math.normalizesafe(to.xz)), -1f, 1f));
            if (turn > plan.Length / (2f * radius))
            {
                // TRANSLATORS: why a railway crossover cannot be built here
                plan.Problem = Translations.Mark("The track bends too much here for a crossover.");
                return plan;
            }

            if ((Stations.PlatformGuard.SplitRefusal(em, plan.Segment, plan.T) ?? Freight.FreightGuard.SplitRefusal(em, plan.Segment, plan.T)) is string platform && plan.Node == Entity.Null)
            {
                plan.Problem = platform;
                return plan;
            }

            float3 way = tunnel.Curve.Direction(at);
            float2 forward = math.normalizesafe(way.xz, new float2(1f, 0f));
            bool fromSurface = how.Method == DigMethod.CutAndCover || how.Method == DigMethod.ImmersedTube;
            plan.Chamber = TunnelCrossovers.Chamber(new System.Numerics.Vector3(plan.At.x, plan.At.y, plan.At.z), new System.Numerics.Vector2(forward.x, forward.y),
                plan.Length, bores, fromSurface, half);
            if (plan.Chamber.Exists)
            {
                plan.Problem = TunnelCrossovers.Refusal(plan.Chamber, GroundModel.Current, (x, z) => MapSession.GroundHeight(x, z), UndergroundTunnels.WaterAt, out DigClass ground);
                if (!plan.Valid) return plan;
                plan.Cavern = TunnelCrossovers.Price(plan.Chamber, bores, ground, GroundAt(plan.At) - plan.Chamber.Floor);
                if (Blocks(em, plan) is string blocked)
                {
                    plan.Problem = blocked;
                    return plan;
                }
            }

            bool wired = (plan.Section.Overhead & OverheadWires.RailCatenary) != 0;
            plan.SwitchCents = 4 * Core.Transit.StationPricing.TurnoutCents(size, rail.Kind, wired, liveLine: !how.UnderConstruction);
            plan.Days = CrossoverTrackDays + (plan.Chamber.Exists ? TunnelConstruction.TotalDays(plan.Cavern.Days) : 0);
            return plan;
        }

        /// <summary>What stands in the way of a crossover's cavern, or null.</summary>
        static string Blocks(EntityManager em, TunnelCrossoverPlan plan)
        {
            var volumes = new List<UndergroundVolume>();
            plan.Chamber.Volumes(UndergroundKind.Tunnel, -1, volumes);
            var exempt = new HashSet<long> { UndergroundIndex.OwnerId(em, plan.Segment) };
            if (plan.Node != Entity.Null) AddSegmentsAt(em, plan.Node, exempt);
            float r = plan.Chamber.Length;
            List<UndergroundVolume> others = UndergroundIndex.CollectNear(em, new float4(plan.At.x - r, plan.At.z - r, plan.At.x + r, plan.At.z + r), RoundaboutSearchHalfWidth);
            others.RemoveAll(v => v.Kind == UndergroundKind.Tunnel && exempt.Contains(v.Owner.Id));
            foreach (Clash clash in ClashCheck.Find(volumes, others))
            {
                return UndergroundTunnels.BlockedText(clash.Owner);
            }

            return null;
        }

        /// <summary>The least distance between two railway tracks of a cross-section beside each other, metres; 0 for one track.</summary>
        static float LeastTrackStep(CrossSection section)
        {
            float least = 0f, last = float.NaN;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.Rail) continue;
                float at = section.LaneOffset(i), step = at - last;
                if (!float.IsNaN(last) && (least <= 0f || step < least)) least = step;
                last = at;
            }

            return least;
        }

        /// <summary>Whether a line in a tunnel runs straight on through a node into one other piece with the same tracks.</summary>
        static bool StraightOn(EntityManager em, Entity node, Entity segment, out Entity other)
        {
            other = Entity.Null;
            DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (arms.Length != 2) return false;
            other = arms[0].Segment == segment ? arms[1].Segment : arms[0].Segment;
            if (other == segment || !UndergroundTunnels.IsInTunnel(em, other)) return false;
            CrossSection a = SegmentCrossSection.Read(em, segment), b = SegmentCrossSection.Read(em, other);
            if (a.Id != b.Id || a.Lanes.Count != b.Lanes.Count) return false;
            RoadSegment x = em.GetComponentData<RoadSegment>(segment), y = em.GetComponentData<RoadSegment>(other);
            float2 u = math.normalizesafe(RoadGeometry.ArmDirection(x.Curve, x.Start == node).xz), v = math.normalizesafe(RoadGeometry.ArmDirection(y.Curve, y.Start == node).xz);
            return math.dot(u, v) < -0.99f;
        }

        /// <summary>
        /// Builds a scissors crossover in the railway tunnel at a point (<see cref="PlanTunnelCrossover"/>): the tunnel is cut
        /// there, its tracks joined both ways across, and both tracks closed for the works. Returns false, changing nothing
        /// but perhaps the cut, when it cannot be laid; <paramref name="plan"/> says why.
        /// </summary>
        public static bool BuildTunnelCrossover(EntityManager em, float3 p, TerraformContext context, out TunnelCrossoverPlan plan)
        {
            plan = PlanTunnelCrossover(em, p);
            if (!plan.Valid) return false;
            var touched = new HashSet<Entity>();
            if (plan.Node == Entity.Null)
            {
                plan.Node = SplitSegment(em, plan.Segment, plan.T, touched);
                Commit(em, touched);
            }

            if (!LayCrossover(em, plan.Node))
            {
                // TRANSLATORS: why a railway crossover cannot be built here
                plan.Problem = Translations.Mark("The tracks here cannot be joined.");
                return false;
            }

            var arms = new List<Entity>();
            foreach (NodeSegment at in em.GetBuffer<NodeSegment>(plan.Node, isReadOnly: true)) arms.Add(at.Segment);
            arms.Sort((a, b) => CompareOrder(em, a, b));
            plan.Segment = arms[0];
            AddEquipment(em, arms[0], plan.Cavern.EquipmentCents);
            bool building = false;
            foreach (Entity arm in arms) building |= em.GetComponentData<RoadTunnel>(arm).UnderConstruction;
            if (!building)
            {
                // Built with the tunnel it takes no longer; later, no train runs through while the switches go in.
                foreach (Entity arm in arms) RoadWorksSystem.Start(em, arm, RoadWorksKind.Rebuild, plan.Days, phased: false, context);
            }

            Touch(em, plan.Node);
            return true;
        }

        static void AddEquipment(EntityManager em, Entity segment, long cents)
        {
            RoadTunnel t = em.GetComponentData<RoadTunnel>(segment);
            t.EquipmentCents = math.max(0L, t.EquipmentCents + cents);
            t.UpkeepPerYearCents = math.max(0L, t.UpkeepPerYearCents + (long)math.round(cents * TunnelUpkeep.EquipmentShare));
            em.SetComponentData(segment, t);
        }

        /// <summary>Joins every track at a node to the one beside it beyond the node, to both sides: the two diagonals of a scissors crossover.</summary>
        static bool LayCrossover(EntityManager em, Entity node)
        {
            NetworkInput input = LaneNetworkSystem.ReadInput(em, out Entity[] segments, out Entity[] nodes);
            int n = System.Array.IndexOf(nodes, node);
            if (n < 0) return false;
            List<LaneRule> had = input.Nodes[n].Junction?.LaneRules;
            List<TrackLink> possible = ImportTrackLinks.At(input, n, ImportTrackLinks.Every(input, n)), game = ImportTrackLinks.At(input, n, had);
            var rules = new List<LaneRule>();
            if (had != null) rules.AddRange(had);
            int before = rules.Count;
            foreach (OsmStreetControl side in new[] { default, ImportCrossovers.StepsLeft })
            {
                foreach (OsmStreetControl place in new[] { default, ImportCrossovers.OffMiddle })
                {
                    foreach (LaneRule rule in ImportCrossovers.Rules(possible, game, OsmStreetControl.Crossover | side | place))
                    {
                        if (!rules.Contains(rule)) rules.Add(rule);
                    }
                }
            }

            if (rules.Count == before || rules.Count > LaneConnections.MaxRules) return false;
            var elements = new List<JunctionLaneRule>(rules.Count);
            foreach (LaneRule rule in rules) elements.Add(LaneConnectionEditor.ToElement(rule, segments));
            return LaneConnectionEditor.SetRules(em, node, elements);
        }

        /// <summary>Takes a crossover's diagonals away again at the node at a point; other lane rules there stay. Returns the segment that holds its equipment, or Null when there is none.</summary>
        public static Entity RemoveTunnelCrossover(EntityManager em, float3 at, long equipmentCents)
        {
            Entity node = Entity.Null;
            using (var query = em.CreateEntityQuery(typeof(RoadNode), typeof(JunctionLaneRule)))
            using (NativeArray<Entity> nodes = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity n in nodes)
                {
                    if (math.distance(Position(em, n), at) < 0.5f && (node == Entity.Null || CompareOrder(em, n, node) < 0)) node = n;
                }
            }

            if (node == Entity.Null || !TunnelLine.CrossoverAt(em, node, out _, out _)) return Entity.Null;
            var arms = new List<Entity>();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true)) arms.Add(s.Segment);
            arms.Sort((a, b) => CompareOrder(em, a, b));
            var kept = new List<JunctionLaneRule>();
            foreach (JunctionLaneRule rule in em.GetBuffer<JunctionLaneRule>(node, isReadOnly: true))
            {
                if (!TunnelLine.IsDiagonal(em, node, rule, out _)) kept.Add(rule);
            }

            foreach (Entity arm in arms)
            {
                // The works that were laying it stop, unless works on the tunnel's utility lines joined them (#1745).
                if (em.HasComponent<RoadWorks>(arm) && em.GetComponentData<RoadWorks>(arm).Kind == RoadWorksKind.Rebuild
                    && !TunnelOperationsSystem.WorksOnLines(em, arm))
                {
                    em.RemoveComponent<RoadWorks>(arm);
                }
            }

            if (UndergroundTunnels.IsInTunnel(em, arms[0])) AddEquipment(em, arms[0], -equipmentCents);
            LaneConnectionEditor.SetRules(em, node, kept);
            return arms[0];
        }
    }
}
