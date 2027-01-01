using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Every change to the road graph goes through here: building roads (with
    /// snapping, splitting and new junctions where roads cross) and bulldozing.
    /// Called from commands at a tick boundary, on the main thread. The read-only
    /// queries (FindNode, FindSegment) are also used by the road tool for its
    /// preview, so the preview snaps exactly like the real build.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        public static Entity GetOrCreateNetwork(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(RoadNetwork));
            if (query.TryGetSingletonEntity<RoadNetwork>(out Entity network))
            {
                return network;
            }

            network = em.CreateEntity(typeof(RoadNetwork));
            em.SetName(network, "RoadNetwork");
            return network;
        }

        public static uint GetVersion(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(RoadNetwork));
            return query.TryGetSingleton(out RoadNetwork network) ? network.Version : 0u;
        }

        static float s_EndpointSnap = RoadSpec.SnapRadius;

        /// <summary>
        /// Runs <paramref name="build"/> (a <see cref="BuildRoad(EntityManager, Bezier3, CrossSection, RoadVerticalMode, TerraformContext, out TerraformResult, out RoadGrading.StructureResult)"/>
        /// or <see cref="Plan(EntityManager, Bezier3, CrossSection, RoadVerticalMode, TerraformContext)"/>) with the
        /// ends joining existing roads within <paramref name="radius"/> metres instead of
        /// <see cref="RoadSpec.SnapRadius"/>: roads laid side by side closer than that
        /// must not join each other at their ends.
        /// </summary>
        public static T WithEndpointSnap<T>(float radius, System.Func<T> build)
        {
            float old = s_EndpointSnap;
            s_EndpointSnap = math.max(0.01f, radius);
            try
            {
                return build();
            }
            finally
            {
                s_EndpointSnap = old;
            }
        }

        // ---------------------------------------------------------------- spatial index (issue #566)

        static World s_IndexWorld;
        static RoadSpatialGrid s_NodeGrid, s_SegmentGrid;
        static readonly Dictionary<int, Entity> s_NodeOf = new Dictionary<int, Entity>(), s_SegmentOf = new Dictionary<int, Entity>();

        // The index kept from the last batch that asked (issue #1100), and the world, road version and counts it matched.
        static World s_KeptWorld;
        static ulong s_KeptSequence;
        static uint s_KeptVersion;
        static int s_KeptNodes, s_KeptSegments;

        /// <summary>How much wider than asked the index is searched, metres, so rounding never leaves out what the scan finds.</summary>
        const float IndexPad = 0.05f;

        /// <summary>
        /// Runs <paramref name="build"/> with a spatial index of the road nodes and
        /// segments (a <see cref="RoadSpatialGrid"/>), so <see cref="FindNode"/>,
        /// <see cref="FindSegment(EntityManager, float3, float, out float)"/> and the
        /// crossing search look only near where they are asked instead of at every
        /// road: an import of thousands of streets (<c>ImportStreetsCommand</c>) is
        /// then about linear rather than quadratic. The answers are the plain scan's
        /// (candidates are tested as the scan tests them, ties to the lower entity
        /// index in both). The index is built here from the world and kept up to date
        /// by the editor's own changes; it is only for a batch of edits that run
        /// inside <paramref name="build"/>, through this editor, on one world.
        /// </summary>
        public static T WithSpatialIndex<T>(EntityManager em, System.Func<T> build) => WithSpatialIndex(em, build, keep: false);

        /// <summary>
        /// As <see cref="WithSpatialIndex{T}(EntityManager, System.Func{T})"/>; with <paramref name="keep"/> the index is
        /// kept afterwards (issue #1100) and the next batch that keeps it takes it up again instead of reading every road
        /// node and segment of the world anew, as long as the world is the same and its roads were not changed in between
        /// (the road network's version and its numbers of nodes and segments are those it was left with). A city import's
        /// batches keep it while more of them are to come; a batch that does not keep it drops it when it is done.
        /// </summary>
        public static T WithSpatialIndex<T>(EntityManager em, System.Func<T> build, bool keep)
        {
            if (s_IndexWorld != null)
            {
                return build(); // already indexed (a nested batch)
            }

            long phase = ImportPhases.Start();
            int nodeCount, segmentCount;
            using (var nodes = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>())) nodeCount = nodes.CalculateEntityCount();
            using (var segments = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>())) segmentCount = segments.CalculateEntityCount();
            bool reuse = s_KeptWorld == em.World && s_KeptSequence == em.World.SequenceNumber && s_NodeGrid != null &&
                         s_KeptVersion == GetVersion(em) && s_KeptNodes == nodeCount && s_KeptSegments == segmentCount;
            s_KeptWorld = null;
            if (!reuse) BuildIndex(em);
            ImportPhases.Stop(reuse ? "batch: spatial index taken up" : "batch: spatial index built", phase);
            s_IndexWorld = em.World;
            bool kept = false;
            try
            {
                T result = build();
                kept = keep;
                return result;
            }
            finally
            {
                s_IndexWorld = null;
                if (kept)
                {
                    s_KeptWorld = em.World;
                    s_KeptSequence = em.World.SequenceNumber;
                    s_KeptVersion = GetVersion(em);
                    using (var nodes = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>())) s_KeptNodes = nodes.CalculateEntityCount();
                    using (var segments = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>())) s_KeptSegments = segments.CalculateEntityCount();
                }
                else
                {
                    ForgetSpatialIndex();
                }
            }
        }

        /// <summary>Drops the spatial index kept between a city import's batches (a load, the import's end).</summary>
        public static void ForgetSpatialIndex()
        {
            if (s_IndexWorld != null) return; // in use
            s_KeptWorld = null;
            s_NodeGrid = s_SegmentGrid = null;
            s_NodeOf.Clear();
            s_SegmentOf.Clear();
        }

        static void BuildIndex(EntityManager em)
        {
            s_NodeGrid = new RoadSpatialGrid();
            s_SegmentGrid = new RoadSpatialGrid();
            s_NodeOf.Clear();
            s_SegmentOf.Clear();
            using (var nodes = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>()))
            using (NativeArray<Entity> entities = nodes.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadNode> data = nodes.ToComponentDataArray<RoadNode>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++) IndexNode(entities[i], data[i].Position);
            }

            using (var segments = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = segments.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadSegment> data = segments.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++) IndexSegment(entities[i], data[i].Curve);
            }
        }

        /// <summary>Whether the queries on this world go through the spatial index.</summary>
        static bool Indexed(EntityManager em) => s_IndexWorld != null && em.World == s_IndexWorld;

        static void IndexNode(Entity node, float3 position)
        {
            s_NodeOf[node.Index] = node;
            s_NodeGrid.Add(node.Index, position.x, position.z);
        }

        /// <summary>A segment's box is its curve's control points' on the ground, which never change once it is laid (only heights do).</summary>
        static void IndexSegment(Entity segment, in Bezier3 curve)
        {
            float4 b = curve.BoundsXZ();
            s_SegmentOf[segment.Index] = segment;
            s_SegmentGrid.Add(segment.Index, b.x, b.y, b.z, b.w);
        }

        static void Unindex(RoadSpatialGrid grid, Dictionary<int, Entity> of, Entity e)
        {
            if (of.TryGetValue(e.Index, out Entity held) && held == e)
            {
                of.Remove(e.Index);
                grid.Remove(e.Index);
            }
        }

        // ---------------------------------------------------------------- queries

        /// <summary>
        /// The order of road entities every machine agrees on (#1017): the persistent id, and
        /// only for an entity without one (none the editor makes) its entity index after every id.
        /// Entity indices differ between a host that reused freed ones and a player who joined
        /// from a snapshot, and between worlds of one process, so they never decide anything saved.
        /// </summary>
        public static ulong OrderKey(EntityManager em, Entity e)
        {
            ulong id = PersistentIds.Of(em, e);
            return id != 0 ? id : (1UL << 63) | (uint)e.Index;
        }

        /// <summary>Compares two entities by <see cref="OrderKey"/>.</summary>
        public static int CompareOrder(EntityManager em, Entity a, Entity b) => OrderKey(em, a).CompareTo(OrderKey(em, b));

        /// <summary>Closest node within radius of p (on XZ), or Entity.Null; of nodes as near, the lowest persistent id.</summary>
        public static Entity FindNode(EntityManager em, float3 p, float radius)
        {
            Entity best = Entity.Null;
            ulong bestKey = 0;
            float radiusSq = radius * radius, bestSq = radiusSq;
            if (Indexed(em))
            {
                // The spatial index (issue #566): only the nodes near p, tested as the scan below tests them.
                var near = new List<int>();
                s_NodeGrid.Query(p.x - radius - IndexPad, p.z - radius - IndexPad, p.x + radius + IndexPad, p.z + radius + IndexPad, near);
                foreach (int key in near)
                {
                    Entity e = s_NodeOf[key];
                    if (!em.Exists(e) || !em.HasComponent<RoadNode>(e)) continue;
                    float d = Bezier3.DistanceSqXZ(em.GetComponentData<RoadNode>(e).Position, p);
                    if (d > radiusSq) continue;
                    ulong order = OrderKey(em, e);
                    if (RoadSpatialGrid.Nearer(d, order, bestSq, bestKey, best != Entity.Null))
                    {
                        bestSq = d;
                        best = e;
                        bestKey = order;
                    }
                }

                return best;
            }

            using var query = em.CreateEntityQuery(typeof(RoadNode));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadNode> nodes = query.ToComponentDataArray<RoadNode>(Allocator.Temp);
            for (int i = 0; i < nodes.Length; i++)
            {
                float d = Bezier3.DistanceSqXZ(nodes[i].Position, p);
                if (d > radiusSq) continue;
                ulong key = OrderKey(em, entities[i]);
                if (RoadSpatialGrid.Nearer(d, key, bestSq, bestKey, best != Entity.Null))
                {
                    bestSq = d;
                    best = entities[i];
                    bestKey = key;
                }
            }

            return best;
        }

        /// <summary>Closest segment within radius of p (on XZ), or Entity.Null; t is the closest point on it.</summary>
        public static Entity FindSegment(EntityManager em, float3 p, float radius, out float t) => FindSegment(em, p, radius, out t, null);

        /// <summary>The nearest segment of one network (roads, tram track or railway) within <paramref name="radius"/>; null network for any.</summary>
        public static Entity FindSegment(EntityManager em, float3 p, float radius, out float t, Core.Roads.Lanes.TrackNetwork? network)
        {
            Entity best = Entity.Null;
            ulong bestKey = 0;
            float bestDistance = radius;
            t = 0f;
            if (Indexed(em))
            {
                // The spatial index (issue #566): only the segments whose bounds come near p.
                var near = new List<int>();
                s_SegmentGrid.Query(p.x - radius - IndexPad, p.z - radius - IndexPad, p.x + radius + IndexPad, p.z + radius + IndexPad, near);
                foreach (int key in near)
                {
                    Entity e = s_SegmentOf[key];
                    if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                    TrySegment(em, e, em.GetComponentData<RoadSegment>(e).Curve, p, radius, network, ref best, ref bestKey, ref bestDistance, ref t);
                }

                return best;
            }

            using var query = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < segments.Length; i++)
            {
                TrySegment(em, entities[i], segments[i].Curve, p, radius, network, ref best, ref bestKey, ref bestDistance, ref t);
            }

            return best;
        }

        /// <summary>One segment of <see cref="FindSegment(EntityManager, float3, float, out float, Core.Roads.Lanes.TrackNetwork?)"/>: nearer, or as near with a lower persistent id (#1017).</summary>
        static void TrySegment(EntityManager em, Entity segment, in Bezier3 curve, float3 p, float radius, Core.Roads.Lanes.TrackNetwork? network,
            ref Entity best, ref ulong bestKey, ref float bestDistance, ref float t)
        {
            if (s_AsIfGone.Contains(segment)) return;   // #1765
            float4 bounds = curve.BoundsXZ();
            if (p.x < bounds.x - radius || p.x > bounds.z + radius || p.z < bounds.y - radius || p.z > bounds.w + radius)
            {
                return;
            }

            float ct = curve.ClosestT(p);
            float d = math.sqrt(Bezier3.DistanceSqXZ(curve.Position(ct), p));
            if (d > radius) return;
            ulong key = OrderKey(em, segment);
            if (RoadSpatialGrid.Nearer(d, key, bestDistance, bestKey, best != Entity.Null) &&
                (network == null || SegmentCrossSection.Read(em, segment).Network == network.Value))
            {
                bestDistance = d;
                best = segment;
                bestKey = key;
                t = ct;
            }
        }

        /// <summary>
        /// Where a road drawn to p would attach: an existing node, a point on a
        /// segment, or p itself. Used by the tool preview and by BuildRoad.
        /// </summary>
        public static float3 SnapPoint(EntityManager em, float3 p, out bool snapped)
        {
            // As BuildRoad snaps an end on the ground: not to a landmark deck's middle overhead (#591).
            float level = OnGround(p).y;
            Entity node = FindJoinableNode(em, p, RoadSpec.SnapRadius, level);
            if (node != Entity.Null)
            {
                snapped = true;
                return em.GetComponentData<RoadNode>(node).Position;
            }

            Entity segment = FindJoinableSegment(em, p, RoadSpec.SnapRadius, level, out float t);
            if (segment != Entity.Null)
            {
                snapped = true;
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float along = t * data.Length;
                if (along < RoadSpec.SnapRadius)
                {
                    return em.GetComponentData<RoadNode>(data.Start).Position;
                }

                if (data.Length - along < RoadSpec.SnapRadius)
                {
                    return em.GetComponentData<RoadNode>(data.End).Position;
                }

                return data.Curve.Position(t);
            }

            snapped = false;
            return new float3(p.x, 0f, p.z);
        }

        /// <summary>Whether a road along this curve would be accepted by BuildRoad (ignoring snapping).</summary>
        public static bool IsBuildable(in Bezier3 curve)
        {
            if (curve.Length() < RoadSpec.MinSegmentLength)
            {
                return false;
            }

            float4 bounds = curve.BoundsXZ();
            if (MapSession.HasMap)
            {
                TerrainMap terrain = MapSession.Current;
                MapDefinition map = terrain.Definition;
                if (!map.Contains(bounds.xy) || !map.Contains(bounds.zw))
                {
                    return false;
                }

                // No roads through water (sea, rivers, lakes) until there are bridges.
                int steps = math.max(2, (int)(curve.Length() / map.CellSize));
                for (int i = 0; i <= steps; i++)
                {
                    float3 p = curve.Position(i / (float)steps);
                    if (terrain.IsWater(p.xz))
                    {
                        return false;
                    }
                }

                return true;
            }

            float limit = SimConstants.MapHalfSize;
            return bounds.x >= -limit && bounds.y >= -limit && bounds.z <= limit && bounds.w <= limit;
        }

        // ---------------------------------------------------------------- edits

        /// <summary>
        /// Builds a road along the curve. Ends snap to nearby nodes or split nearby
        /// segments; wherever the road crosses an existing road, both are split and
        /// joined with a junction. Returns the number of segments created.
        /// </summary>
        public static int BuildRoad(EntityManager em, Bezier3 curve) =>
            BuildRoad(em, curve, TerraformContext.ScenarioEditor, out _);

        /// <summary>
        /// Builds a road and, with a map open, grades the ground under each new
        /// segment through layer 1. The grading is priced in the given context.
        /// </summary>
        public static int BuildRoad(EntityManager em, Bezier3 curve, TerraformContext context, out TerraformResult grading) =>
            BuildRoad(em, curve, null, context, out grading);

        /// <summary>The cross-section new roads get when none is given: the default preset for the game's traffic side.</summary>
        public static CrossSection DefaultCrossSection() =>
            RoadPresets.Get(RoadPresets.Default, GameSetup.Current.TrafficSides.Road);

        /// <summary>
        /// Builds a road with the given cross-section (null for the default preset)
        /// and grades the ground under each new segment through layer 1, priced in
        /// the given context. Segments of existing roads split by the new one keep
        /// their own cross-sections.
        /// </summary>
        public static int BuildRoad(EntityManager em, Bezier3 curve, CrossSection section, TerraformContext context, out TerraformResult grading) =>
            BuildRoad(em, curve, section, RoadVerticalMode.FollowTerrain, context, out grading, out _);

        /// <summary>
        /// Works out what building a road would do, changing nothing: whether it is
        /// allowed, its profile, earthworks, viaducts and price. The road tool's
        /// preview and <see cref="BuildRoad(EntityManager, Bezier3, CrossSection, RoadVerticalMode, TerraformContext, out TerraformResult, out RoadGrading.StructureResult)"/>
        /// both use it, so the preview never promises what the build refuses.
        /// </summary>
        public static RoadPlan Plan(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, TerraformContext context,
            DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default)
        {
            RoadPlan plan = Plan(em, curve, section, mode, context, estimate: true, dig, layout, shape);
            section ??= DefaultCrossSection();
            plan.StateRoad = RoadCosts.IsState(section);
            // The lines its tunnels are to carry need room in the bores, and some may not lie beside the traffic (#1745).
            if (plan.Valid && OpenSquare.Simulation.Underground.TunnelOperationsSystem.LinesRefusal(plan, section) is string lines)
            {
                plan.Tunnel.Problem = lines;
                plan.Tunnel.Deeper = float.NaN;
                plan.Issue = RoadPlan.Problem.Tunnel;
            }

            // And those its bridges are to carry need room under the deck, some an open or a large one (#1765).
            if (plan.Valid && BridgeOperations.LinesProblem(em, plan, section) is BridgeLineProblem under && under != BridgeLineProblem.None)
            {
                plan.BridgeIssue = new BridgeIssue { Kind = BridgeIssueKind.Lines, Lines = under };
                plan.Issue = RoadPlan.Problem.Bridge;
            }

            if (plan.Valid && context != TerraformContext.ScenarioEditor)
            {
                Bezier3 flat = curve;
                flat.A.y = flat.B.y = flat.C.y = flat.D.y = 0f;
                plan.Construction = OpenSquare.Simulation.Utilities.UtilityEditor.RoadBuildCost(section, flat, flat.Length());   // trenches by the ground (#233)
                plan.Construction.Add(RoadCostItem.Railway, plan.SwitchCents);   // the switches where it branches off track (#1147)
                plan.UpkeepPerYearCents = RoadCosts.UpkeepPerYear(section, flat.Length()).Total;
                plan.UpkeepPerYearCents += plan.SwitchUpkeepCents;   // turnouts cost 3 % a year, point ends their own (#1395)
                if (plan.Bridges.Count > 0)
                {
                    plan.UpkeepPerYearCents += BridgeUpkeepPerYearCents(plan.Bridges, section.TotalWidth);   // #153
                }

                plan.Wood = Zoning.WoodlandWorks.OfPlan(plan, section);   // #1823
                plan.WoodCents = Zoning.WoodlandWorks.FeeCents(plan.Wood);

                if (context == TerraformContext.Game)
                {
                    // How long the road outside its tunnels takes to build (#152), as BuildRoad will schedule it.
                    var works = new RoadBuildQuantities
                    {
                        Class = section.Class,
                        Width = section.TotalWidth,
                        Length = math.max(0.0, flat.Length() - plan.Tunnel.Length),
                        Cut = plan.Earthworks.Cut,
                        Fill = plan.Earthworks.Fill,
                        StructureLength = plan.Structures.Length,
                        Structures = plan.Structures.Bridges,
                        DigCostBp = MapSession.HasMap && plan.Profile.Count > 0
                            ? RoadGrading.CuttingDigCostBp(MapSession.Current, plan.Profile.ToArray(),
                                plan.OnStructure.Count == plan.Profile.Count ? plan.OnStructure.ToArray() : null, 0f)
                            : 10_000,
                    };
                    plan.BuildDays = works.Length > 0.5
                        ? OpenSquare.Core.Setup.ConstructionSpeeds.Days(RoadWorksRules.Current.BuildDays(works), OpenSquare.Core.Setup.GameSetup.Current.ConstructionSpeed)
                        : 0;
                }
            }

            return plan;
        }

        /// <summary>The design-rules cheat (issue #894): grade and curve limits refuse nothing (a curve that folds on itself still does).</summary>
        static bool IgnoreDesignRules => GameSetup.Current?.Has(Cheats.IgnoreDesignRules) ?? false;

        static RoadPlan Plan(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, TerraformContext context, bool estimate,
            DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default, float2? endHeights = null)
        {
            // The heights the ends were drawn at: which of two decks one over the other an end takes (#925).
            long phase = ImportPhases.Start();   // where an import's time goes (issue #1100)
            float2 drawn = endHeights ?? new float2(curve.A.y, curve.D.y);
            // A tram, light railway or bus road that dives in the middle of a street gets a ramp there (#1679).
            if (section != null && mode.Tunnels()) (shape.Tunnel.InStreetStart, shape.Tunnel.InStreetEnd) = StreetEnds.Of(em, curve, section);
            var plan = new RoadPlan { Mode = mode, Dig = dig, Layout = layout, Shape = shape };
            section ??= DefaultCrossSection();
            plan.BridgeWish = WishOf(em, shape, section, context);
            plan.MaxGrade = LineGrade(section);
            plan.Grades = UndergroundTunnels.GradesOf(section); // in a tunnel, and on a short ramp to it (#1763)
            plan.NoGradeLimits = s_AsItStood || IgnoreDesignRules;
            plan.AsMapped = ImportsAsMapped;
            if (section.Validate().Count > 0)
            {
                plan.Issue = RoadPlan.Problem.BadCrossSection;
                return plan;
            }

            // A railway curves no tighter than its kind's least radius (a train slows for any curve too tight for its line speed).
            if (RailSections.RailOf(section) is Core.Rail.RailCrossSection railway)
            {
                plan.Railway = true;
                plan.Radius = RailSections.MinRadius(curve);
                plan.LeastRadius = Core.Rail.RailRules.Current.MinCurveRadius(railway.Kind, 0f, railway.GaugeMm);
                ImportRailCurve(curve, plan);   // a city import's limits (#1116, RoadNetworkEditor.ImportRail.cs)
                if (plan.Radius < plan.LeastRadius && !(IgnoreDesignRules && plan.Radius >= ImportCurves.FoldRadius))
                {
                    plan.Issue = RoadPlan.Problem.TooTightCurve;
                    return plan;
                }
            }
            else
            {
                // A road curves no tighter than its class's least radius for its design speed outside towns;
                // an urban street may, and traffic slows to the advised speed there (RoadCurves).
                float limitKmh = section.SpeedLimit * 3.6f;
                plan.Radius = RailSections.MinRadius(curve);
                // A slip road (#1244) is designed for the link design speed, not its road's.
                plan.LeastRadius = RoadCurves.MinRadius(section.Class, limitKmh, section.Link);
                if (s_ImportCurve.HasValue ? ImportCurveRefuses(curve, section, limitKmh, plan) : RoadCurves.Refuses(section.Class, plan.Radius, limitKmh, section.Link))
                {
                    // An imported piece built as mapped over its limit (#1245, RoadNetworkEditor.ImportOverLimit.cs) goes on;
                    // a curve that folds on itself does not.
                    if (!(s_ImportOverLimit || IgnoreDesignRules) || plan.Radius < ImportCurves.FoldRadius)
                    {
                        plan.Issue = RoadPlan.Problem.TooTightCurve;
                        return plan;
                    }

                    if (s_ImportOverLimit) plan.OverLimit = RoadPlan.Problem.TooTightCurve;
                }

                plan.AdvisedSpeedKmh = RoadCurves.AdvisedSpeedKmh(section.Class, plan.Radius, limitKmh, section.Link);
            }

            curve.A.y = curve.B.y = curve.C.y = curve.D.y = 0f;
            float flatLength = curve.Length();
            if (flatLength < RoadSpec.MinSegmentLength)
            {
                plan.Issue = RoadPlan.Problem.TooShort;
                return plan;
            }

            if (!InsideMap(curve))
            {
                plan.Issue = RoadPlan.Problem.OutsideMap;
                return plan;
            }

            // As BuildRoad resolves them, at the level each new end would stand (a landmark deck joins only at its own, #591).
            ImportPhases.Stop("plan: section, curve, map edge", phase);
            phase = ImportPhases.Start();
            Entity startNode = PeekEndpoint(em, curve.A, out float3 start, out bool startFree, EndElevation(mode, shape.StartElevation), drawn.x,
                out Entity startSplit, out float startSplitT, shape.StartLevel);
            Entity endNode = PeekEndpoint(em, curve.D, out float3 end, out bool endFree, EndElevation(mode, shape.EndElevation), drawn.y,
                out Entity endSplit, out float endSplitT, shape.EndLevel);

            // A new end at a drawn platform (#1388, A7): no switch or junction on its stretch, nor within a switch's length of it.
            if (PlatformEndRefusal(em, startNode, startFree, startSplit, startSplitT) is string atStart)
            {
                plan.Issue = RoadPlan.Problem.Platform;
                plan.PlatformReason = atStart;
                return plan;
            }

            if (PlatformEndRefusal(em, endNode, endFree, endSplit, endSplitT) is string atEnd)
            {
                plan.Issue = RoadPlan.Problem.Platform;
                plan.PlatformReason = atEnd;
                return plan;
            }

            // Two systems' running tracks are kept apart outside the depots (#433): no metro end on a main line.
            if ((!startFree && KeepsApart(em, section, startNode, startSplit, plan)) || (!endFree && KeepsApart(em, section, endNode, endSplit, plan)))
            {
                plan.Issue = RoadPlan.Problem.SystemsApart;
                return plan;
            }

            // A railway joins track in a bend or branch only where its curve has room along both arms (#1154).
            // The track tool's rule: an import keeps the junctions as mapped (as it does the systems' links, #433).
            if (plan.Railway && !s_AllowSystemLinks && (!startFree || !endFree) && TrackBendHasNoRoom(em, startFree ? Entity.Null : startNode, endFree ? Entity.Null : endNode, curve, section, plan))
            {
                plan.Issue = plan.SwitchNeed > 0f ? RoadPlan.Problem.SwitchRoom : RoadPlan.Problem.TrackBend; // no room for a switch (#1147)
                return plan;
            }

            // A road with an end on a road in the air is a ramp (#164): it comes down on structures
            // where high and on an embankment lower down, never as earth piled under the deck; its
            // free end stands on the ground. BuildRoad builds it with the plan's mode and shape.
            if (ViaductRamps.MustElevate(mode.Elevates(), !startFree && Aloft(start), !endFree && Aloft(end)))
            {
                mode = RoadVerticalMode.ConstantSlopeElevated;
                shape.StartElevation = shape.EndElevation = 0f;
                plan.Mode = mode;
                plan.Shape = shape;
                plan.Ramp = true;
            }
            else if (MustTunnelToDeck(em, mode, startFree ? Entity.Null : startNode, endFree ? Entity.Null : endNode))
            {
                // Its end on a landmark's deck under the ground: it comes out of a tunnel there (#925, RoadNetworkEditor.DeckEnds.cs).
                mode = RoadVerticalMode.ConstantSlopeTunnel;
                shape.StartElevation = shape.EndElevation = 0f;
                plan.Mode = mode;
                plan.Shape = shape;
                plan.TunnelRamp = true;
            }

            ImportPhases.Stop("plan: ends", phase);
            phase = ImportPhases.Start();

            // Bridges come with viaducts; other roads stay out of the water.
            bool buildable = mode.Elevates() || IsBuildable(curve);
            ImportPhases.Stop("plan: water along the line", phase);
            if (!buildable)
            {
                plan.Issue = RoadPlan.Problem.Water;
                return plan;
            }

            if (startFree) start.y += EndElevation(mode, shape.StartElevation);
            if (endFree) end.y += EndElevation(mode, shape.EndElevation);
            var exempt = new HashSet<long>(); // by persistent id (#1077)
            if (mode.Tunnels())
            {
                AddSegmentsAt(em, startNode, exempt);
                AddSegmentsAt(em, endNode, exempt);
                // An end on a tunnel's middle joins that tunnel, which is split there as it is built (#1679).
                foreach (Entity joined in new[] { startSplit, endSplit })
                {
                    if (joined == Entity.Null) continue;
                    exempt.Add(UndergroundIndex.OwnerId(em, joined));
                    UndergroundTunnels.ExemptRing(em, joined, exempt);
                }
            }
            if (startNode != Entity.Null && startNode == endNode)
            {
                plan.Issue = RoadPlan.Problem.TooShort;
                return plan;
            }

            curve = curve.WithEnds(start, end);
            plan.StartHeight = start.y;
            plan.EndHeight = end.y;

            // Where it crosses other roads: a junction, or over or under them.
            phase = ImportPhases.Start();
            var stops = new List<(float t, float height)> { (0f, start.y), (1f, end.y) };
            var crossings = CollectCrossings(em, curve, curve.Length(), startNode, endNode);
            PlanUnderpass(em, plan, curve, section, mode, crossings);   // it dips under the streets it meets (#1679, #1763)
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            var before = estimate ? new List<Entity>() : null;
            plan.Water = Bridged(mode) ? CrossingOf(em, map, curve, startNode, startSplit, endNode, endSplit, before) : null; // #1765
            plan.RiverRaised = RaisesRiver(em, map, plan.Water, before);
            PlanCrest(em, plan, map, curve, section, mode, crossings);
            PlanRise(plan, map, curve, section, mode, crossings);   // up to a bridge at the slope chosen (#1765)
            foreach (var crossing in crossings)
            {
                (float startY, float endY) = UnderpassEnds(plan, crossing.tOnRoad, start.y, end.y);
                switch (DecideCrossing(em, crossing.segment, crossing.tOnSegment, crossing.tOnRoad, crossing.point,
                            startY, endY, section, mode, shape.Tunnel, out float height, curve.Direction(crossing.tOnRoad), plan.DipFrom))
                {
                    case CrossingKind.Junction when KeepsApart(em, section, crossing.segment, plan):
                        plan.Issue = RoadPlan.Problem.SystemsApart;
                        break;
                    case CrossingKind.Junction when (Stations.PlatformGuard.SplitRefusal(em, crossing.segment, crossing.tOnSegment) ??
                                                     Freight.FreightGuard.SplitRefusal(em, crossing.segment, crossing.tOnSegment) ??
                                                     UndergroundTunnels.DeckSplitRefusal(em, crossing.segment) ??
                                                     BridgeSplitRefusal(em, crossing.segment, crossing.tOnSegment)) is string platform: // #1363: or on a loading place
                        // A junction or a level crossing on a drawn platform's stretch (#1388, A7).
                        plan.Issue = RoadPlan.Problem.Platform;
                        plan.PlatformReason = platform;
                        break;
                    case CrossingKind.Junction:
                        plan.Junctions++;
                        stops.Add((crossing.tOnRoad, height));
                        exempt.Add(UndergroundIndex.OwnerId(em, crossing.segment));
                        UndergroundTunnels.ExemptRing(em, crossing.segment, exempt);
                        break;
                    case CrossingKind.Separate:
                        plan.GradeSeparations++;
                        if (plan.Valid && PierBlocks(em, crossing.segment, crossing.tOnSegment, crossing.tOnRoad, crossing.point,
                                startY, endY, mode, section, shape.Tunnel, curve.Direction(crossing.tOnRoad), plan.DipFrom))
                        {
                            plan.Issue = RoadPlan.Problem.Pier;
                        }

                        break;
                    case CrossingKind.NoLevelCrossing:
                        plan.Issue = RoadPlan.Problem.LevelCrossing;
                        break;
                    case CrossingKind.NoGradeSeparatedCrossing:
                        plan.Issue = RoadPlan.Problem.GradeSeparatedLevelCrossing;
                        break;
                    default:
                        plan.Issue = RoadPlan.Problem.CrossingHeight;
                        plan.ClearanceShort = UnderDeckShort(em, crossing.segment, crossing.tOnSegment, crossing.tOnRoad, crossing.point,
                            start.y, end.y, section, mode, curve.Direction(crossing.tOnRoad));
                        break;
                }
            }

            // Over a drawn platform on the level (#1388): a level or grade crossing laid across it. A bridge or tunnel clearing it passes.
            // Nor over a freight loading place, or, a road, through the zone dangerous goods keep free (#1363).
            bool separate = mode.Elevates() || mode.Tunnels();
            if (plan.Valid && AcrossRefusal(em, plan, curve, start.y, end.y, separate, section) is string across)
            {
                plan.Issue = RoadPlan.Problem.Platform;
                plan.PlatformReason = across;
                return plan;
            }

            stops.Sort((x, y) => x.t.CompareTo(y.t));
            ImportPhases.Stop("plan: crossings", phase);
            phase = ImportPhases.Start();
            bool tunnels = map != null && mode.Tunnels();
            List<UndergroundVolume> underground = null;
            if (tunnels && Indexed(em))
            {
                // Under the spatial index (issue #566) the tunnels are checked against what is below near the road only:
                // the road sources look at the segments near it, and what they give is cut to the volumes it can meet.
                float4 box = curve.BoundsXZ();
                underground = NearRoad(UndergroundIndex.CollectNear(em, box, TunnelSourceReach), box);
            }
            else if (tunnels)
            {
                underground = UndergroundIndex.Collect(em);
            }

            if (plan.Crest)
            {
                stops.AddRange(plan.Underpass);
                plan.Breaks.AddRange(plan.Underpass);
                stops.Sort((x, y) => x.t.CompareTo(y.t));
            }

            if (tunnels)
            {
                BuiltBridgeFoundations.LeaveOut(em, underground, startNode, start, endNode, end, section.Network == TrackNetwork.Rail); // #1686
            }

            // Under water a tunnelled road dives to tunnel depth at its grade and climbs back out:
            // its bends are nodes of their own (breaks), so each piece keeps an even slope.
            var dives = new HashSet<float>();
            if (tunnels)
            {
                foreach ((float t, float height) bend in plan.Underpass)
                {
                    stops.Add(bend);
                    dives.Add(bend.t);
                    plan.Breaks.Add(bend);
                }

                stops.Sort((x, y) => x.t.CompareTo(y.t));
                var bends = new List<(float t, float height)>();
                for (int i = 1; i < stops.Count; i++)
                {
                    TunnelDives.Plan(map, curve, stops[i - 1], stops[i], section, plan.Grades, shape.Tunnel.Ramps, bends, dig, shape.Tunnel.Form,
                        UndergroundTunnels.OverheadOf(section, shape.Tunnel), UndergroundTunnels.WideOf(section, shape.Tunnel), // #1757: a bore dug for its overhead line; #1763: for car shuttles
                        plan.AsMapped || s_AllowSystemLinks);
                }

                foreach ((float t, float height) bend in bends)
                {
                    stops.Add(bend);
                    dives.Add(bend.t);
                    plan.Breaks.Add(bend);
                }

                stops.Sort((x, y) => x.t.CompareTo(y.t));
            }

            // A tunnel runs on through a dive's bends: the pieces between junctions are assessed together.
            // Its mouths are put in the ground first (#1763): what is bridged and graded is what lies outside them.
            var group = new TunnelDives.Group();
            s_Crossing = plan.Water; // for the bridge of each piece (#1765)
            TunnelMouthPlans mouths = tunnels ? PlaceMouths(em, map, curve, stops, dives, section, mode, plan.MaxGrade, dig, shape.Tunnel,
                plan.StreetRoof ? plan.DipFrom : 0f, startNode, startSplit, endNode, endSplit) : null;
            plan.Hills = map == null ? null : HillsNear(em, curve.BoundsXZ(), mouths);
            for (int i = 1; i < stops.Count; i++)
            {
                if (stops[i].t - stops[i - 1].t < 1e-4f)
                {
                    continue;
                }

                Bezier3 piece = curve.Sub(stops[i - 1].t, stops[i].t);
                float3[] profile = PieceProfile(map, piece, stops[i - 1].height, stops[i].height, mode, plan.MaxGrade);
                bool[] tunnel = tunnels ? mouths.Tunnel[i] : new bool[profile.Length];
                bool[] structure = map != null && Bridged(mode)
                    ? PlanBridges(em, map, piece, profile, section, plan, PlanEnds(em, stops, i, crossings, startNode, startSplit, startSplitT, endNode, endSplit, endSplitT), tunnels ? tunnel : null) // nothing on the ground is in a tunnel's way (#1001)
                    : new bool[profile.Length];
                if (tunnels)
                {
                    group.Add(profile, tunnel, stops[i - 1].t, stops[i].t);
                    if (i == stops.Count - 1 || !dives.Contains(stops[i].t))
                    {
                        group.Assess(map, plan, section, dig, layout, underground, exempt, context == TerraformContext.Game, shape.Tunnel, mouths.Next());
                    }
                }

                if (mode != RoadVerticalMode.FollowTerrain)
                {
                    plan.Grade = math.max(plan.Grade, RoadGrading.SteepestGrade(profile));
                }

                plan.PieceStarts.Add(plan.Profile.Count);
                plan.Profile.AddRange(profile);
                plan.OnStructure.AddRange(structure);
                plan.InTunnel.AddRange(tunnel);
                if (map == null)
                {
                    continue;
                }

                for (int k = 0; k < profile.Length; k++)
                {
                    if (!structure[k] && !tunnel[k] && map.IsWater(profile[k].xz))
                    {
                        plan.Issue = plan.Valid ? RoadPlan.Problem.Water : plan.Issue;
                    }
                }

                if (!estimate)
                {
                    continue;
                }

                bool[] graded = mode == RoadVerticalMode.FollowTerrain ? null : structure;
                float3[] bed = profile;
                bool[] dug = tunnel;
                RoadGrading.BankToAbutments(ref bed, ref graded, ref dug); // #1765
                float[] depths = graded != null && Bridged(mode) ? RoadGrading.StructureDepths(bed, SpansOf(plan.Bridges[plan.Bridges.Count - 1])) : null;
                // Retaining walls instead of slopes (issue #571): priced with the road's structures.
                if (plan.Shape.Walls)
                {
                    plan.Structures += new RoadGrading.StructureResult { Cost = RoadGrading.RoadWalls(map, bed, graded, dug, section.HalfWidth, context, 0, apply: false) / 100.0 };
                }

                if (mode != RoadVerticalMode.FollowTerrain)
                {
                    RoadGrading.StopAtBridges(ref bed, ref graded, ref dug, ref depths, plan.Shape.BridgeAtStart && i == 1, plan.Shape.BridgeAtEnd && i == stops.Count - 1);
                }

                TerraformResult earth = RoadGrading.GradeOutsideTunnels(map, bed, graded, dug, section.HalfWidth, context, apply: false, walls: plan.Shape.Walls, depths: depths, hills: plan.Hills);
                plan.Earthworks.Volume += earth.Volume;
                plan.Earthworks.Cost += earth.Cost;
                plan.Earthworks.Cut += earth.Cut;
                plan.Earthworks.Fill += earth.Fill;
                plan.Structures += Bridged(mode)
                    ? Priced(plan.Bridges[plan.Bridges.Count - 1], context)
                    : RoadGrading.Structures(map, profile, structure, section.HalfWidth * 2f, context);
            }

            s_Crossing = null;

            // A last piece too short to plan leaves its group unassessed.
            group.Assess(map, plan, section, dig, layout, underground, exempt, context == TerraformContext.Game, shape.Tunnel, mouths?.Next());
            ImportPhases.Stop("plan: profiles, bridges, tunnels, water", phase);
            phase = ImportPhases.Start();

            if (mode == RoadVerticalMode.FollowTerrain && plan.Profile.Count > 1)
            {
                plan.Grade = RoadGrading.SteepestGrade(plan.Profile.ToArray());
            }

            // A glass-topped vacuum tube is never laid underground (#1179): glass is for the open air.
            if (plan.Tunnel.Problem == null && RailSections.RailOf(section) is Core.Rail.RailCrossSection { Glazed: true } && plan.InTunnel.Contains(true))
            {
                plan.Tunnel.Problem = Core.Rail.TubeView.GlazedUnderground;
                plan.Tunnel.Deeper = float.NaN;
            }

            if (plan.Valid && plan.Tunnel.Problem != null)
            {
                plan.Issue = RoadPlan.Problem.Tunnel;
            }

            // Constant slopes keep to the class's limit (a little slack for rounding). Track keeps to it
            // even on the ground: a train cannot climb what a road may, so a railway over steep ground is graded or bridged.
            // A ramp up or down to a deck too steep for its viaduct or tunnel is told it is too steep, the cause (#925).
            bool rampFails = (plan.Ramp || plan.TunnelRamp) && (plan.Issue == RoadPlan.Problem.Bridge || plan.Issue == RoadPlan.Problem.Tunnel);
            if ((plan.Valid || rampFails) && (mode != RoadVerticalMode.FollowTerrain || section.Network != TrackNetwork.Road) && TooSteep(em, plan, mode, curve, section, startNode, startSplit, endNode, endSplit))
            {
                // An imported piece built as mapped over its limit (#1245) keeps a ramp's real clash (a bridge, a tunnel) as its reason.
                if (s_ImportOverLimit && plan.Valid && plan.OverLimit == RoadPlan.Problem.None) plan.OverLimit = RoadPlan.Problem.TooSteep;
                else if (!s_ImportOverLimit && !plan.NoGradeLimits) plan.Issue = RoadPlan.Problem.TooSteep;
            }

            CheckPathOnBridge(plan, section); // #1765

            // How long it would have to be to climb from end to end within the limit (a ramp off a viaduct, #164).
            if (plan.Issue == RoadPlan.Problem.TooSteep)
            {
                float least = ViaductRamps.LeastLength(plan.EndHeight - plan.StartHeight, mode.Tunnels() ? plan.Grades.Normal : plan.MaxGrade);
                plan.LeastLength = least > flatLength + 0.5f ? least : 0f;
            }

            // Airport cones and protected views (issue #573): what the road raises off the ground keeps under them.
            if (plan.Valid)
            {
                CheckHeightLimits(map, plan, section.HalfWidth);
            }

            // Under a landmark bridge's deck (issue #571): its towers and piers, and the room under its underside.
            if (plan.Valid)
            {
                CheckUnderLandmarks(em, plan, section.HalfWidth, SectionClearance.Over(section));
            }

            // Under the bridges built with the road tools, all along it and over its whole width (#1765).
            if (plan.Valid)
            {
                CheckUnderBridges(em, plan, section);
            }

            if (plan.Valid)
            {
                CheckOtherLines(em, plan, section, mode); // monorails, funiculars, cable cars (#1765)
            }

            // On the ground not over what an airport uses (issue #1703).
            if (plan.Valid)
            {
                CheckAirports(em, map, plan, section.HalfWidth);
            }

            // A street across a standing station's platform on the level has no room for the train (issue #824).
            if (plan.Valid && !plan.Railway && context == TerraformContext.Game && Transport.TransportEditor.StreetAcrossStandingStation(em, Densified(plan), section.HalfWidth))
            {
                plan.Issue = RoadPlan.Problem.StationPlatform;
            }

            ImportPhases.Stop("plan: grades, height limits, landmarks, stations", phase);
            return plan;
        }

        /// <summary>The planned centre line as points at most 2 m apart within each piece, for what asks how near the street runs.</summary>
        static List<(float x, float y, float z)> Densified(RoadPlan plan)
        {
            var points = new List<(float x, float y, float z)>(plan.Profile.Count * 2);
            for (int i = 0; i < plan.Profile.Count; i++)
            {
                float3 p = plan.Profile[i];
                bool joined = i > 0 && !plan.PieceStarts.Contains(i);
                if (joined)
                {
                    float3 q = plan.Profile[i - 1];
                    int steps = (int)math.ceil(math.distance(p, q) / 2f);
                    for (int k = 1; k < steps; k++)
                    {
                        float3 m = math.lerp(q, p, k / (float)steps);
                        points.Add((m.x, m.y, m.z));
                    }
                }

                points.Add((p.x, p.y, p.z));
            }

            return points;
        }

        /// <summary>How far beyond a road's bounds an underground volume can still meet its tunnels, metres: wider than any bore and its clearance.</summary>
        const float TunnelSearchPad = 100f;

        /// <summary>
        /// How far from a road's bounds the segments the volume sources look at can lie, metres:
        /// the search pad plus the widest bore, shaft or module offset a segment's volumes stray from its bounds.
        /// </summary>
        const float TunnelSourceReach = 300f;

        /// <summary>
        /// Adds to <paramref name="into"/> the road segments whose bounds meet <paramref name="box"/>
        /// (min.x, min.z, max.x, max.z) and returns true under the spatial index; false, adding none, without it.
        /// </summary>
        internal static bool NearSegments(EntityManager em, float4 box, List<Entity> into)
        {
            if (!Indexed(em))
            {
                return false;
            }

            var keys = new List<int>();
            s_SegmentGrid.Query(box.x - IndexPad, box.y - IndexPad, box.z + IndexPad, box.w + IndexPad, keys);
            foreach (int key in keys)
            {
                Entity e = s_SegmentOf[key];
                if (em.Exists(e) && em.HasComponent<RoadSegment>(e)) into.Add(e);
            }

            return true;
        }

        /// <summary>
        /// The volumes that come within <see cref="TunnelSearchPad"/> of a road's
        /// bounds (min.xy, max.xy), in their order: the only ones its tunnels can
        /// meet, so the check gives what the whole list gives.
        /// </summary>
        static List<UndergroundVolume> NearRoad(List<UndergroundVolume> volumes, float4 bounds)
        {
            var near = new List<UndergroundVolume>();
            foreach (UndergroundVolume v in volumes)
            {
                float reach = v.HalfWidth + TunnelSearchPad;
                if (math.max(v.A.X, v.B.X) + reach < bounds.x || math.min(v.A.X, v.B.X) - reach > bounds.z ||
                    math.max(v.A.Z, v.B.Z) + reach < bounds.y || math.min(v.A.Z, v.B.Z) - reach > bounds.w)
                {
                    continue;
                }

                near.Add(v);
            }

            return near;
        }

        static float3[] PieceProfile(TerrainMap map, in Bezier3 piece, float startHeight, float endHeight, RoadVerticalMode mode, float maxGrade)
        {
            if (mode != RoadVerticalMode.FollowTerrain)
            {
                return RoadGrading.ConstantProfile(piece, startHeight, endHeight);
            }

            if (map != null)
            {
                return RoadGrading.Profile(map, piece, startHeight, endHeight, maxGrade);
            }

            float3[] flat = RoadGrading.ConstantProfile(piece, startHeight, endHeight);
            return flat;
        }

        enum CrossingKind
        {
            Junction,
            Separate,
            Refused,
            /// <summary>Level, but a railway there forbids level crossings.</summary>
            NoLevelCrossing,
            /// <summary>Level, but a motorway or expressway there never meets track on the level.</summary>
            NoGradeSeparatedCrossing,
        }

        /// <summary>
        /// Whether a new road meets an existing one where they cross, or passes
        /// over or under it: a viaduct passes over a road it clears by what that road
        /// needs (<see cref="SectionClearance"/>) plus the thinnest deck of any design (the bridge
        /// designer then asks the real one; a city import, whose heights are planned, a plain viaduct's), and any road passes under a bridge,
        /// however low, whose deck, girder or arch clears it from one edge of the road to the
        /// other (#1765). Level roads join (the junction takes the existing road's height),
        /// on a viaduct only when the new road is carried on structures too (a
        /// junction in the air, #164); any other road meeting a bridge, or a
        /// crossing too close to pass and too far apart to join, is refused.
        /// <paramref name="along"/>: the new road's direction there, for a slanted crossing.
        /// <paramref name="dipFrom"/>: how deep the new road's tunnel starts where it dips under what it meets (<see cref="RoadPlan.DipFrom"/>), 0 without a dip.
        /// </summary>
        static CrossingKind DecideCrossing(EntityManager em, Entity segment, float tOnSegment, float tOnRoad, float3 point,
            float startHeight, float endHeight, CrossSection section, RoadVerticalMode mode, in TunnelWish wish, out float height, float3 along = default, float dipFrom = 0f)
        {
            RoadSegment existing = em.GetComponentData<RoadSegment>(segment);
            float ground = MapSession.HasMap ? MapSession.Current.HeightAt(point.xz) : 0f;
            height = RoadHeight(em, segment, existing, tOnSegment);
            float mine = mode == RoadVerticalMode.FollowTerrain ? ground : math.lerp(startHeight, endHeight, tOnRoad);
            float over = mine - height;

            CrossSection other = SegmentCrossSection.Read(em, segment);
            if (mode.Elevates() && over >= ClearanceUnderNew(em, segment, other) + (ImportsAsMapped ? RoadEngineering.DeckDepth : BridgeRules.Current.ThinnestDeck()))
            {
                return CrossingKind.Separate;
            }

            // Tunnels pass under what is above them, and roads pass over tunnels, with the tunnel's roof between.
            // In a tunnel as the plan has it: from the depth of the bores asked for (their form, the design a
            // railway's overhead line is fixed with, #1757, and car shuttles, #1763), or of its dip. Shallower, the new road is in an open cutting there.
            if (mode.Tunnels() && ground - mine >= (dipFrom > 0f ? dipFrom : UndergroundTunnels.TunnelFrom(section, wish))
                && -over >= UndergroundTunnels.PassesUnder(section))
            {
                return CrossingKind.Separate;
            }

            if (existing.InTunnelAt(tOnSegment, ground, UndergroundTunnels.ClearFrom(em, segment))
                && over >= UndergroundTunnels.PassesUnder(other))
            {
                return CrossingKind.Separate;
            }

            bool existingOnStructure = KeptBridges.OnStructure(em, segment, existing, tOnSegment, ground);
            if (existingOnStructure && over < 0f && RoomUnder(em, segment, existing, tOnSegment, mine, section, along) >= 0f)
            {
                return CrossingKind.Separate;
            }

            // On a low bridge (#1765) a road level with it still joins it, as at its ends on the banks; one well below has no
            // room to pass and would bury what the bridge is over. The import joins its low bridges as OSM's nodes say.
            bool high = height - ground >= RoadEngineering.ViaductFrom;
            if (existingOnStructure && !high && !ImportsAsMapped && -over > RoadEngineering.JoinTolerance)
            {
                return CrossingKind.Refused;
            }

            // On the viaduct only a road carried on structures too, level with it there, joins it: in the air (#164).
            if (existingOnStructure && high && !ViaductRamps.JoinsAtHeight(mode.Elevates(), over, RoadEngineering.JoinTolerance))
            {
                return CrossingKind.Refused;
            }

            // A constant slope that meets a road far off its line would bend into a junction
            // it was not drawn to have; only roads close to level join.
            if (mode != RoadVerticalMode.FollowTerrain && math.abs(over) > RoadEngineering.JoinTolerance)
            {
                return CrossingKind.Refused;
            }

            // High-speed lines, metros and third-rail lines never cross a street on the level;
            // motorways and expressways never meet a railway or tram track on it.
            if (RailSections.LevelCrossingForbidden(section, other))
            {
                return RailSections.GradeSeparatedRoadForbids(section, other) ? CrossingKind.NoGradeSeparatedCrossing : CrossingKind.NoLevelCrossing;
            }

            return CrossingKind.Junction;
        }

        /// <summary>
        /// Whether a railway drawn with <paramref name="section"/> would join, at
        /// <paramref name="node"/> (or, with none, on the segment it <paramref name="splits"/>, on the level its end takes),
        /// track of another system no train of its runs on (#433,
        /// <see cref="Core.Transit.TrainRoutes.TracksJoin"/>): the kinds go in the plan.
        /// </summary>
        static bool KeepsApart(EntityManager em, CrossSection section, Entity node, Entity splits, RoadPlan plan)
        {
            if (RailSections.RailOf(section) == null) return false;
            if (node == Entity.Null) return splits != Entity.Null && KeepsApart(em, section, splits, plan);
            return MeetsApart(em, section, node, Entity.Null, plan);
        }

        /// <summary>Whether <paramref name="segment"/> rebuilt as <paramref name="section"/> would meet, at either end, track it must keep apart from (#433).</summary>
        static bool SystemsMeetAt(EntityManager em, Entity segment, CrossSection section)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            return MeetsApart(em, section, data.Start, segment, null) || MeetsApart(em, section, data.End, segment, null);
        }

        /// <summary>Whether a segment other than <paramref name="except"/> at <paramref name="node"/> (its own list of segments) is track to keep apart from.</summary>
        static bool MeetsApart(EntityManager em, CrossSection section, Entity node, Entity except, RoadPlan plan)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return false;
            using NativeArray<NodeSegment> at = em.GetBuffer<NodeSegment>(node, isReadOnly: true).ToNativeArray(Allocator.Temp);
            foreach (NodeSegment s in at)
            {
                if (s.Segment != except && em.Exists(s.Segment) && KeepsApart(em, section, s.Segment, plan)) return true;
            }

            return false;
        }

        static bool s_AllowSystemLinks;

        /// <summary>
        /// Why the last <c>BuildRoad</c> built nothing (its plan's problem), or <see cref="RoadPlan.Problem.None"/>: the city import
        /// keeps it for each street it refuses, for the network audit (issue #1098).
        /// </summary>
        public static RoadPlan.Problem LastRefusal { get; private set; }

        /// <summary>The numbers behind <see cref="LastRefusal"/> in plain developer English ("grade 14.2 % over 10 %"), or null.</summary>
        public static string LastRefusalDetail { get; private set; }

        /// <summary>The last <c>BuildRoad</c>'s refused plan, for the reason the player reads (#1181, <see cref="RoadPlanText"/>), or null.</summary>
        public static RoadPlan LastRefusedPlan { get; private set; }

        static string RefusalDetail(RoadPlan plan)
        {
            System.IFormatProvider inv = System.Globalization.CultureInfo.InvariantCulture;
            switch (plan.Issue)
            {
                case RoadPlan.Problem.TooSteep:
                    return string.Format(inv, "grade {0:0.#} % over {1:0.#} %", plan.Grade * 100f, plan.MaxGrade * 100f);
                case RoadPlan.Problem.TooTightCurve:
                    return string.Format(inv, "radius {0:0} m under {1:0} m", plan.Radius, plan.LeastRadius);
                case RoadPlan.Problem.Bridge:
                    return string.Format(inv, "bridge {0} at {1:0} m, short by {2:0.#} m over {3}", plan.BridgeIssue.Kind, plan.BridgeIssue.At, plan.BridgeIssue.Short, plan.BridgeIssue.Over);
                case RoadPlan.Problem.Tunnel:
                    return "tunnel: " + (plan.Tunnel.Problem ?? "?");
                case RoadPlan.Problem.CrossingHeight:
                    return string.Format(inv, "crossing height, clearance short by {0:0.#} m", plan.ClearanceShort);
                case RoadPlan.Problem.HeightLimit:
                    return string.Format(inv, "height limit {0}, over by {1:0.#} m", plan.HeightLimitSource, plan.HeightLimitShort);
                case RoadPlan.Problem.SystemsApart:
                    return string.Format(inv, "systems apart: {0} onto {1}", plan.ApartKinds.drawn, plan.ApartKinds.other);
                case RoadPlan.Problem.Platform:
                    return "platform: " + (plan.PlatformReason ?? "?"); // #1388
                default:
                    return null;
            }
        }

        /// <summary>
        /// Junctions between two systems' tracks built while <see cref="AllowingSystemLinks"/>
        /// ran (#433): a real map's links, counted for the import's summary.
        /// </summary>
        public static int SystemLinksBuilt { get; private set; }

        /// <summary>
        /// Runs <paramref name="build"/> letting railways join track of another system
        /// (#433), counting each such junction in <see cref="SystemLinksBuilt"/> (reset
        /// here): a real map's metro-to-main-line links (a depot connection, a shared
        /// station throat) are imported as they stand, whatever order their pieces come
        /// in. The player's track tool never does this.
        /// </summary>
        public static T AllowingSystemLinks<T>(System.Func<T> build)
        {
            bool was = s_AllowSystemLinks;
            s_AllowSystemLinks = true;
            if (!was) SystemLinksBuilt = 0;
            try
            {
                return build();
            }
            finally
            {
                s_AllowSystemLinks = was;
            }
        }

        // The import's curve limits for the street being built (issue #1123): its radius read over a length of road, and whether it is a ramp.
        static (float radius, bool ramp)? s_ImportCurve;

        /// <summary>
        /// Runs <paramref name="build"/> holding an imported street's curves to the import's limits
        /// (issue #1123, <see cref="ImportCurves"/>) instead of the road tool's: its radius is
        /// <paramref name="roadRadius"/>, read over a length of the street, not the tightest point of
        /// the curve between two OSM points, and a ramp keeps to its own speed's least radius. A curve
        /// that folds on itself is still refused. The player's road tool never does this.
        /// </summary>
        public static T WithImportCurve<T>(float roadRadius, bool ramp, System.Func<T> build)
        {
            (float, bool)? was = s_ImportCurve;
            s_ImportCurve = (roadRadius, ramp);
            try
            {
                return build();
            }
            finally
            {
                s_ImportCurve = was;
            }
        }

        /// <summary>Whether the import's limits refuse a road curve (issue #1123); fills the plan's radius and least radius.</summary>
        static bool ImportCurveRefuses(in Bezier3 curve, CrossSection section, float limitKmh, RoadPlan plan)
        {
            (float radius, bool ramp) import = s_ImportCurve.Value;
            var a = new System.Numerics.Vector2(curve.A.x, curve.A.z);
            float built = ImportCurves.BezierRadius(a, new System.Numerics.Vector2(curve.B.x, curve.B.z),
                new System.Numerics.Vector2(curve.C.x, curve.C.z), new System.Numerics.Vector2(curve.D.x, curve.D.z));
            if (built < ImportCurves.FoldRadius)
            {
                plan.Radius = built;
                plan.LeastRadius = ImportCurves.FoldRadius;
                return true;
            }

            plan.Radius = import.radius;
            plan.LeastRadius = ImportCurves.LeastRadius(section.Class, limitKmh, import.ramp);
            return ImportCurves.Refuses(section.Class, import.radius, limitKmh, import.ramp);
        }

        /// <summary>Whether a railway drawn with <paramref name="section"/> may not join <paramref name="segment"/>'s track (#433).</summary>
        static bool KeepsApart(EntityManager em, CrossSection section, Entity segment, RoadPlan plan)
        {
            if (RailSections.RailOf(section) is not Core.Rail.RailCrossSection mine ||
                RailSections.RailOf(SegmentCrossSection.Read(em, segment)) is not Core.Rail.RailCrossSection theirs ||
                Core.Transit.TrainRoutes.TracksJoin(mine.Kind, theirs.Kind))
            {
                return false;
            }

            // An import lets a real map's link through, and counts it.
            if (s_AllowSystemLinks)
            {
                if (plan != null) plan.SystemLinks++;
                return false;
            }

            if (plan != null) plan.ApartKinds = (mine.Kind, theirs.Kind);
            return true;
        }

        /// <summary>
        /// Where a road end would attach, without changing anything: the node it
        /// joins (or null) and the point with its height; <paramref name="free"/>
        /// when it would be a new node standing on its own (not on another road).
        /// </summary>
        static Entity PeekEndpoint(EntityManager em, float3 p, out float3 position, out bool free, float elevation = 0f, float drawnHeight = 0f) =>
            PeekEndpoint(em, p, out position, out free, elevation, drawnHeight, out _, out _);

        /// <summary>As the other, and the segment an end on a segment's middle would split, and where (#1388); null when it splits none.</summary>
        static Entity PeekEndpoint(EntityManager em, float3 p, out float3 position, out bool free, float elevation, float drawnHeight,
            out Entity splits, out float splitT, float? chosen = null)
        {
            free = false;
            splits = Entity.Null;
            splitT = 0f;
            // The same choice as ResolveEndpoint: a landmark deck's middle overhead is not joined (#591).
            float level = OnGround(p).y + elevation;
            Entity node = FindJoinableNode(em, new float3(p.x, drawnHeight, p.z), s_EndpointSnap, level, chosen);
            if (node != Entity.Null)
            {
                position = Position(em, node);
                return node;
            }

            Entity segment = FindJoinableSegment(em, p, s_EndpointSnap, level, out float t, chosen);
            if (segment != Entity.Null)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float along = t * data.Length;
                if (along < s_EndpointSnap)
                {
                    position = Position(em, data.Start);
                    return data.Start;
                }

                if (data.Length - along < s_EndpointSnap)
                {
                    position = Position(em, data.End);
                    return data.End;
                }

                position = data.Curve.Position(t);
                splits = segment;
                splitT = t;
                return Entity.Null;
            }

            position = OnGround(p);
            free = true;
            return Entity.Null;
        }

        /// <summary>
        /// Why a new road's end is refused for a drawn platform (#1388, A7), or null: an end on a node that would become a
        /// junction beside a platform's end, or on a segment's middle within a platform's stretch.
        /// </summary>
        static string PlatformEndRefusal(EntityManager em, Entity node, bool free, Entity splits, float splitT)
        {
            if (free) return null;
            if (node != Entity.Null) return Stations.PlatformGuard.NodeRefusal(em, node) ?? Freight.FreightGuard.NodeRefusal(em, node) ?? UndergroundTunnels.DeckNodeRefusal(em, node);
            return splits != Entity.Null ? Stations.PlatformGuard.SplitRefusal(em, splits, splitT) ?? Freight.FreightGuard.SplitRefusal(em, splits, splitT) ?? UndergroundTunnels.DeckSplitRefusal(em, splits) ?? BridgeSplitRefusal(em, splits, splitT) : null;
        }

        static bool InsideMap(in Bezier3 curve)
        {
            float4 bounds = curve.BoundsXZ();
            if (MapSession.HasMap)
            {
                MapDefinition map = MapSession.Current.Definition;
                return map.Contains(bounds.xy) && map.Contains(bounds.zw);
            }

            float limit = SimConstants.MapHalfSize;
            return bounds.x >= -limit && bounds.y >= -limit && bounds.z <= limit && bounds.w <= limit;
        }

        /// <summary>
        /// Builds a road with the given cross-section (null for the default preset)
        /// and vertical mode. Following the terrain, the profile follows the ground
        /// and the ground is graded to it; with a constant slope the road rises
        /// evenly between its junctions, and the ground is cut and filled to it, or
        /// (elevated) the high parts go on a viaduct and only cuttings are dug.
        /// Earthworks are priced in the context; viaducts in <paramref name="structures"/>.
        /// A road whose <see cref="Plan"/> is not valid is not built (returns 0).
        /// </summary>
        public static int BuildRoad(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, TerraformContext context,
            out TerraformResult grading, out RoadGrading.StructureResult structures, DigMethod? dig = null,
            TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default, List<Entity> createdSegments = null)
        {
            grading = default;
            structures = default;
            LastRefusal = RoadPlan.Problem.None;
            LastRefusalDetail = null;
            LastRefusedPlan = null;
            LastOverLimit = RoadPlan.Problem.None;
            LastOverLimitDetail = null;
            section ??= DefaultCrossSection();
            var drawn = new float2(curve.A.y, curve.D.y); // which of two stacked decks each end takes (#925)
            curve.A.y = curve.B.y = curve.C.y = curve.D.y = 0f;
            long phase = ImportPhases.Start();   // where an import's time goes (issue #1100)
            RoadPlan checkedPlan = Plan(em, curve, section, mode, context, estimate: false, dig, layout, shape, drawn);
            ImportPhases.Stop("road: plan (all of it)", phase);
            if (!checkedPlan.Valid)
            {
                LastRefusal = checkedPlan.Issue;
                LastRefusalDetail = RefusalDetail(checkedPlan);
                LastRefusedPlan = checkedPlan;
                return 0;
            }

            // Felled along the plan, before the ground moves: the price shown is the price paid (#1823).
            Core.Forestry.ForestStands.Felling wood = Zoning.WoodlandWorks.OfPlan(checkedPlan, section);
            NoteOverLimit(checkedPlan);   // an imported piece built over its limit (#1245, RoadNetworkEditor.ImportOverLimit.cs)
            NoteThroughLandmark(checkedPlan);   // through a landmark's pier as mapped (#1212, RoadNetworkEditor.ImportLandmarks.cs)
            if (s_AllowSystemLinks) SystemLinksBuilt += checkedPlan.SystemLinks;

            // A ramp off a viaduct is built elevated, its free end on the ground (#164).
            mode = checkedPlan.Mode;
            shape = checkedPlan.Shape;

            // Tunnels are priced as road structures, like viaducts.
            structures.Length += checkedPlan.Tunnel.Length;
            structures.Cost += checkedPlan.Tunnel.Cost;

            phase = ImportPhases.Start();
            GetOrCreateNetwork(em);
            var touched = new HashSet<Entity>();
            s_NewSupports = new HashSet<Entity>();

            Entity startNode = ResolveEndpoint(em, curve.A, touched, EndElevation(mode, shape.StartElevation), drawn.x, shape.StartLevel);
            Entity endNode = ResolveEndpoint(em, curve.D, touched, EndElevation(mode, shape.EndElevation), drawn.y, shape.EndLevel);
            if (startNode == endNode)
            {
                s_NewSupports = null;
                Commit(em, touched);
                return 0;
            }

            curve = curve.WithEnds(Position(em, startNode), Position(em, endNode));
            float length = curve.Length();
            float startHeight = curve.A.y, endHeight = curve.D.y;

            // Junctions where the new road crosses existing segments at their level.
            var stops = new List<(float t, Entity node)> { (0f, startNode), (1f, endNode) };
            foreach (var crossing in CollectCrossings(em, curve, length, startNode, endNode))
            {
                // A segment split by an earlier junction of this road: decide on the piece that holds the point now.
                Entity crossed = crossing.segment;
                float tCrossed = crossing.tOnSegment;
                if (!em.Exists(crossed))
                {
                    crossed = FindSegment(em, crossing.point, 1f, out tCrossed);
                }

                (float startY, float endY) = UnderpassEnds(checkedPlan, crossing.tOnRoad, startHeight, endHeight);
                if (crossed != Entity.Null &&
                    DecideCrossing(em, crossed, tCrossed, crossing.tOnRoad, crossing.point,
                        startY, endY, section, mode, shape.Tunnel, out _, curve.Direction(crossing.tOnRoad), checkedPlan.DipFrom) == CrossingKind.Separate)
                {
                    continue;
                }

                Entity node = JoinAtCrossing(em, crossing.segment, crossing.tOnSegment, crossing.point, stops, touched);
                stops.Add((crossing.tOnRoad, node));
            }

            // Each tunnel is its own stretch of road: a node at each portal (and at the bends of a dive under water),
            // unless a junction or another node is already that close.
            float closest = RoadSpec.MinSegmentLength / math.max(length, 1e-3f);
            foreach ((float t, float height) cut in checkedPlan.Breaks)
            {
                bool near = false;
                for (int i = 0; i < stops.Count; i++)
                {
                    near |= math.abs(stops[i].t - cut.t) < closest;
                }

                if (near)
                {
                    continue;
                }

                float3 at = curve.Position(cut.t);
                Entity bend = CreateNode(em, new float3(at.x, cut.height, at.z));
                touched.Add(bend);
                stops.Add((cut.t, bend));
            }

            stops.Sort((x, y) => x.t.CompareTo(y.t));
            bool split = mode.Tunnels() && checkedPlan.TunnelStretches.Count > 0;
            ImportPhases.Stop("road: ends joined, crossed roads split", phase);

            // The road takes time to build (#152): what it involves, read before the ground is graded.
            bool takesTime = context == TerraformContext.Game;
            var works = new RoadBuildQuantities
            {
                Class = section.Class,
                Width = section.TotalWidth,
                DigCostBp = takesTime && MapSession.HasMap && checkedPlan.Profile.Count > 0
                    ? RoadGrading.CuttingDigCostBp(MapSession.Current, checkedPlan.Profile.ToArray(),
                        checkedPlan.OnStructure.Count == checkedPlan.Profile.Count ? checkedPlan.OnStructure.ToArray() : null, 0f)
                    : 10_000,
            };
            double viaductBefore = structures.Length;
            List<Entity> worksSegments = takesTime ? new List<Entity>() : null;

            int created = 0;
            s_Crossing = checkedPlan.Water; // each piece's bridge is designed as planned (#1765)
            List<(Entity, float, float)> bySides = SidesMatter ? new List<(Entity, float, float)>() : null;   // #1729
            var pieces = new List<Entity>();
            for (int i = 1; i < stops.Count; i++)
            {
                (float t0, Entity n0) = stops[i - 1];
                (float t1, Entity n1) = stops[i];
                if (n0 == n1)
                {
                    continue;
                }

                Bezier3 piece = curve.Sub(t0, t1).WithEnds(Position(em, n0), Position(em, n1));
                if (DuplicateOf(em, n0, n1, piece, section))
                {
                    continue;
                }

                // In a tunnel stretch the tunnel's limits hold (signs at the portals); the approaches
                // are ordinary roads, elevated where high and in a cutting where low.
                int stretch = split ? StretchOf(checkedPlan.TunnelStretches, t0, t1) : -1;
                CrossSection pieceSection = section;
                RoadVerticalMode pieceMode = split && stretch < 0 ? RoadVerticalMode.ConstantSlopeElevated : mode;
                if (stretch >= 0)
                {
                    int limit = checkedPlan.TunnelStretches[stretch].Run.SpeedLimitKmh;
                    if (limit > 0 && section.SpeedLimit > limit / 3.6f + 0.01f)
                    {
                        pieceSection = section.WithSpeedLimit(limit / 3.6f);
                    }
                }

                phase = ImportPhases.Start();
                Entity segment = CreateSegment(em, n0, n1, piece, pieceSection, pieceMode);
                createdSegments?.Add(segment);
                pieces.Add(segment);
                if (stretch >= 0)
                {
                    // Each piece of the tunnel carries its share of the tunnel's upkeep and load.
                    RoadPlan.TunnelStretch s = checkedPlan.TunnelStretches[stretch];
                    double range = math.max(s.To - s.From, 1e-6f);
                    double from = math.saturate((t0 - s.From) / range), to = math.saturate((t1 - s.From) / range);
                    bool opensAtStart = s.From > 1e-4f || !JoinsTunnel(em, n0, segment), opensAtEnd = s.To < 1f - 1e-4f || !JoinsTunnel(em, n1, segment);
                    // Built over the days its design takes, closed to traffic meanwhile (TunnelConstructionSystem).
                    TunnelConstructionSystem.Schedule(em, context, s.Run.Days, out long worksStart, out int worksDays);
                    var whole = new RoadTunnel
                    {
                        Method = s.Run.Method ?? DigMethod.TunnelBoring,
                        Layout = layout,
                        UpkeepPerYearCents = (long)math.round(s.Run.UpkeepPerYear * 100.0),
                        LoadKw = (float)s.Run.LoadKw,
                        Stretch = true,
                        WorksStartMs = worksStart,
                        WorksDays = worksDays,
                        PortalStart = opensAtStart ? s.Run.PortalStart : TunnelPortalKind.Auto,
                        PortalEnd = opensAtEnd ? s.Run.PortalEnd : TunnelPortalKind.Auto,
                        HoodStart = opensAtStart ? s.Run.HoodStart : 0f,
                        HoodEnd = opensAtEnd ? s.Run.HoodEnd : 0f,
                        Form = s.Run.Form,
                        Mooring = s.Run.Mooring,
                        Fittings = s.Run.Fittings,
                        Sidewalks = s.Run.Sidewalks, // #1744
                        Overhead = s.Run.Overhead, // #1757
                        OverheadBore = s.Run.Overhead,
                        EquipmentCents = (long)math.round((s.Run.EquipmentCost - s.Run.PortalsCost) * 100.0),
                        PortalsCents = (long)math.round(s.Run.PortalsCost * 100.0),
                    };
                    em.AddComponentData(segment, whole.Part(from, to));
                    KeepApproaches(em, segment, opensAtStart && from <= 1e-6 ? s.Run.ApproachStart : MouthApproach.Auto, opensAtEnd && to >= 1.0 - 1e-6 ? s.Run.ApproachEnd : MouthApproach.Auto);   // #1763
                }
                else if (worksSegments != null)
                {
                    worksSegments.Add(segment);
                    works.Length += piece.Length();
                }

                ImportPhases.Stop("road: segments made", phase);
                phase = ImportPhases.Start();
                GradeSegment(em, segment, section.HalfWidth, section.HalfWidth * 2f, context, ref grading, ref structures, WishOf(em, shape, section, context), newRoad: true, walls: shape.Walls, hills: checkedPlan.Hills,
                    atBridge: (shape.BridgeAtStart && i == 1, shape.BridgeAtEnd && i == stops.Count - 1));
                ImportPhases.Stop("road: graded, bridges and tunnels designed (all of it)", phase);

                touched.Add(n0);
                touched.Add(n1);
                created++;
                bySides?.Add((segment, t0, t1));
            }

            s_Crossing = null;
            s_NewSupports = null;
            FellFor(wood, section, context, ref grading);   // #1823

            if (worksSegments != null && worksSegments.Count > 0)
            {
                // Built over the days its works take, closed to traffic meanwhile (RoadWorksSystem); tunnels have their own.
                works.Cut = grading.Cut;
                works.Fill = grading.Fill;
                works.StructureLength = structures.Length - viaductBefore;
                works.Structures = structures.Bridges;   // the designed bridges of this road (#153); tunnels carry none
                int days = RoadWorksRules.Current.BuildDays(works);
                foreach (Entity segment in worksSegments)
                {
                    RoadWorksSystem.Start(em, segment, RoadWorksKind.Construction, days, phased: false, context);
                }
            }

            created += LayBySides(em, curve, section, bySides, createdSegments, touched);   // #1729: each stretch laid out for its area's sides
            phase = ImportPhases.Start();
            Commit(em, touched);
            ImportPhases.Stop("road: junction shapes of the touched nodes", phase);
            return created;
        }

        /// <summary>
        /// Fells the wood a road, track or roundabout takes (issue #1823). For the municipality's roads the city pays the fee
        /// here and sells the timber; for the state's the fee goes with its earthworks. In the scenario editor it just goes.
        /// </summary>
        static void FellFor(Core.Forestry.ForestStands.Felling wood, CrossSection section, TerraformContext context, ref TerraformResult grading)
        {
            bool game = context == TerraformContext.Game;
            bool city = game && !Zoning.WoodlandWorks.StatePays && RoadCosts.OwnerOf(section) == Core.Transport.TransportOwner.Municipal;
            long fee = game ? Zoning.WoodlandWorks.FeeCents(wood) : 0;
            if (!city) grading.Cost += fee / 100.0;
            Zoning.WoodlandWorks.Fell(wood, citySells: city, city ? fee : 0, city ? 0 : fee);
        }

        /// <summary>
        /// Changes a built road's cross-section in place (lane editing): lanes,
        /// sidewalks, surfaces and utility lines, without demolishing it. A wider
        /// road grades more ground, priced in the context. Returns false if the
        /// cross-section is invalid or the segment does not exist.
        /// </summary>
        public static bool SetCrossSection(EntityManager em, Entity segment, CrossSection section, TerraformContext context, out TerraformResult grading) =>
            SetCrossSection(em, segment, section, context, out grading, out _);

        /// <summary>
        /// As <see cref="SetCrossSection(EntityManager, Entity, CrossSection, TerraformContext, out TerraformResult)"/>;
        /// a wider viaduct also costs the extra deck, in <paramref name="structures"/>. The works
        /// keep half the road open at a time, or with <paramref name="closeRoad"/> close it all and
        /// are done sooner (issue #730). In a tunnel that stands the lanes must fit its bores or be
        /// tunnel works (#1758, <see cref="Underground.TunnelOperationsSystem.PlanLanes"/>): what no works can
        /// make is refused here, for every caller; the works close the tunnel, and its figures follow the lanes.
        /// The caller pays the works (<see cref="Underground.TunnelLanePlan.Cents"/>).
        /// </summary>
        public static bool SetCrossSection(EntityManager em, Entity segment, CrossSection section, TerraformContext context,
            out TerraformResult grading, out RoadGrading.StructureResult structures, bool closeRoad = false)
        {
            grading = default;
            structures = default;
            if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment) || section == null || section.Validate().Count > 0)
            {
                return false;
            }

            // Track under a drawn platform changes only as the platform allows (#1388, A8, X2); and none grows over an airport (#1703).
            if ((Stations.PlatformGuard.SectionRefusal(em, segment, section) ?? Freight.FreightGuard.SectionRefusal(em, segment, section) ?? AirportWideningRefusal(em, segment, section) ?? BridgeSectionRefusal(em, segment, section)) != null)
            {
                return false;
            }

            // Nor may a drawn street stop lose its lane, track or kerb (#1401).
            if (Transport.TransportEditor.StopSectionRefusal(em, segment, section) != null)
            {
                return false;
            }

            float oldHalfWidth = SegmentCrossSection.HalfWidth(em, segment);
            CrossSection old = SegmentCrossSection.Read(em, segment);
            // A railway changed to another kind keeps apart from the other systems it meets at its ends (#433).
            if (RailSections.RailOf(section) is Core.Rail.RailCrossSection changed && RailSections.RailOf(old)?.Kind != changed.Kind &&
                SystemsMeetAt(em, segment, section))
            {
                return false;
            }

            // A separate path gets no strips for vehicles (#1759): it is upgraded to a street, which gives it the street's class.
            if (LaneStripChoices.PathRefusal(old, section) != null)
            {
                return false;
            }

            // In a tunnel: lanes its bores hold, or tunnel works, or not at all (#1758).
            bool paint = RoadPaintEdits.OnlyPaintDiffers(old, section);
            Underground.TunnelLanePlan tunnel = paint ? default : Underground.TunnelOperationsSystem.PlanLanes(em, segment, old, section, context);
            if (tunnel.Problem != null)
            {
                return false;
            }

            SegmentCrossSection.Write(em, segment, section);
            if (paint)
            {
                Repaint(em, segment); // #1406: no ground to move, nothing to dig up, no lanes to make again
                return true;
            }

            Regrade(em, segment, oldHalfWidth, section.HalfWidth, context, ref grading, ref structures, apply: true, BridgeTraffic.Of(section));
            if (section.HalfWidth > oldHalfWidth + 0.01f) FellFor(Zoning.WoodlandWorks.OfSegments(em, new[] { segment }, section.HalfWidth), section, context, ref grading);   // #1823
            Transport.TransportEditor.RefitStreetStops(em, segment, old, section);   // drawn street stops follow their lanes (#1401)

            RoadSegment data = em.GetComponentData<RoadSegment>(segment);

            // The tunnel's figures follow its lanes; tunnel works close it, the road's own rebuild being part of them.
            bool closed = Underground.TunnelOperationsSystem.ApplyLanes(em, segment, tunnel, context);

            // Rebuilding the strips takes roadworks (#152), half the road at a time so the rest stays open unless it is closed.
            float reworked = RoadWorksSystem.ReworkedWidth(old, section);
            bool wider = structures.Bridges.DeckArea > 0.0; // #1765: its bridge gets a wider structure first
            if (!closed && (reworked > 0f || wider) && context == TerraformContext.Game)
            {
                bool phased = !closeRoad && section.Lanes.Count >= 2;
                int days = RoadWorksRules.Current.RebuildDays(section.Class, data.Length, reworked, phased);
                if (wider) days += RoadWorksRules.Current.WideningDays(structures.Bridges, phased);
                RoadWorksSystem.Start(em, segment, wider ? RoadWorksKind.BridgeWidening : RoadWorksKind.Rebuild, days, phased, context);
            }

            Commit(em, new HashSet<Entity> { data.Start, data.End });
            return true;
        }

        /// <summary>
        /// What <see cref="SetCrossSection(EntityManager, Entity, CrossSection, TerraformContext, out TerraformResult, out RoadGrading.StructureResult)"/>
        /// would grade and build, priced in the context, changing nothing (issue #886): the
        /// rebuild's earthworks, the wider deck of its bridges and its walls, so its whole
        /// bill is checked before anything is done. False when it would be refused for its
        /// cross-section or a missing segment.
        /// </summary>
        public static bool PlanCrossSection(EntityManager em, Entity segment, CrossSection section, TerraformContext context,
            out TerraformResult grading, out RoadGrading.StructureResult structures)
        {
            grading = default;
            structures = default;
            if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment) || section == null || section.Validate().Count > 0)
            {
                return false;
            }

            if ((Stations.PlatformGuard.SectionRefusal(em, segment, section) ?? Freight.FreightGuard.SectionRefusal(em, segment, section) ?? AirportWideningRefusal(em, segment, section) ?? BridgeSectionRefusal(em, segment, section)) != null)
            {
                return false;   // #1388: as SetCrossSection refuses it
            }

            if (Transport.TransportEditor.StopSectionRefusal(em, segment, section) != null)
            {
                return false;   // #1401: likewise
            }

            float halfWidth = SegmentCrossSection.HalfWidth(em, segment);
            Regrade(em, segment, halfWidth, section.HalfWidth, context, ref grading, ref structures, apply: false, BridgeTraffic.Of(section));
            if (context == TerraformContext.Game && section.HalfWidth > halfWidth + 0.01f)
                grading.Cost += Zoning.WoodlandWorks.FeeCents(Zoning.WoodlandWorks.OfSegments(em, new[] { segment }, section.HalfWidth)) / 100.0;   // #1823
            return true;
        }

        /// <summary>
        /// The ground and walls of a road rebuilt from <paramref name="oldHalfWidth"/> to
        /// <paramref name="newHalfWidth"/>: a wider one grades more ground (with walls if it
        /// was built with them, #571, the old ones coming down for new ones at the new kerbs);
        /// a narrower walled one brings its walls in (<see cref="NarrowRoadWalls"/>).
        /// </summary>
        static void Regrade(EntityManager em, Entity segment, float oldHalfWidth, float newHalfWidth, TerraformContext context,
            ref TerraformResult grading, ref RoadGrading.StructureResult structures, bool apply, BridgeLoads loads)
        {
            bool walled = IsWalled(em, segment);
            float extraDeck = ExtraDeck(em, segment, oldHalfWidth, newHalfWidth); // #1765: none on a deck built that wide before
            if (apply) NoteWidth(em, segment, oldHalfWidth, newHalfWidth);
            if (newHalfWidth > oldHalfWidth + 0.01f)
            {
                if (walled && apply) OpenSquare.Simulation.Utilities.WaterworksSession.Current?.RemoveRoadWalls(RoadId(em, segment), forget: false);
                RoadSegment road = em.GetComponentData<RoadSegment>(segment);
                GradeSegment(em, segment, newHalfWidth, extraDeck, context, ref grading, ref structures, new BridgeWish { Loads = loads }, walls: walled, apply: apply,
                    atBridge: (BridgeGoesOn(em, road.Start, segment), BridgeGoesOn(em, road.End, segment)));
            }
            else if (walled && newHalfWidth < oldHalfWidth - 0.01f)
            {
                NarrowRoadWalls(em, segment, oldHalfWidth, newHalfWidth, context, ref grading, ref structures, apply);
            }
        }

        /// <summary>A road's open profile points are this close to the ground at its centre line, metres: graded to its level, where walls may stand.</summary>
        const float WallOpenTolerance = 0.5f;

        /// <summary>
        /// A walled road made narrower (#571): its walls come in to the new kerbs
        /// instead of staying where they stood. The strip between the new walls and
        /// the old ones is filled (beside a cutting) or cut (beside an embankment)
        /// to the ground the old walls held, priced as earthworks, and the new walls
        /// are built to hold that ground, priced as the road's structures. With
        /// <paramref name="apply"/> false it is only priced.
        /// </summary>
        static void NarrowRoadWalls(EntityManager em, Entity segment, float oldHalfWidth, float newHalfWidth, TerraformContext context,
            ref TerraformResult grading, ref RoadGrading.StructureResult structures, bool apply)
        {
            if (!MapSession.HasMap)
            {
                return;
            }

            TerrainMap map = MapSession.Current;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            Bezier3 curve = data.Curve;

            // The road as it stands: walls only beside its open stretches, where the ground is at its level.
            float3[] profile = RoadGrading.CurveProfile(curve);
            var closed = new bool[profile.Length];
            bool follows = data.Vertical == RoadVerticalMode.FollowTerrain;
            for (int k = 0; k < profile.Length; k++)
            {
                float ground = map.HeightAt(profile[k].xz);
                if (follows || math.abs(ground - profile[k].y) <= WallOpenTolerance) profile[k].y = ground;
                else closed[k] = true;
            }

            // The ground the old walls held: just beyond them, square to the road.
            float held = oldHalfWidth + Waterworks.RoadWallOffsetM + 1f;
            float Held(float x, float z)
            {
                var p = new float3(x, 0f, z);
                float3 c = curve.Position(curve.ClosestT(p));
                float2 away = p.xz - c.xz;
                float length = math.length(away);
                return length < 1e-3f ? map.HeightAt(p.xz) : map.HeightAt(c.xz + away / length * held);
            }

            // The strip between the new walls and the old ones goes back to that ground.
            float inner = newHalfWidth + Waterworks.RoadWallOffsetM, outer = oldHalfWidth + Waterworks.RoadWallOffsetM + 0.5f;
            float Strip(float2 xz, float h)
            {
                var p = new float3(xz.x, 0f, xz.y);
                float t = curve.ClosestT(p);
                if (t <= 0f || t >= 1f || closed[(int)math.round(t * (profile.Length - 1))]) return h; // past its ends, or on a bridge or in a tunnel
                float d = math.sqrt(Bezier3.DistanceSqXZ(curve.Position(t), p));
                return d <= inner || d > outer ? h : Held(xz.x, xz.y);
            }

            float4 box = curve.BoundsXZ();
            float4 area = new float4(box.xy - (outer + 1f), box.zw + (outer + 1f));
            int spacing = Terraformer.GradingSpacing(map);
            if (spacing > 0)
            {
                TerraformResult earth = Terraformer.GradeDetail(map, area, spacing, Strip, context, double.PositiveInfinity, apply);
                grading.Volume += earth.Volume;
                grading.Cost += earth.Cost;
                grading.Cut += earth.Cut;
                grading.Fill += earth.Fill;
                grading.Applied |= earth.Applied;
            }
            else if (apply)
            {
                // Cells as fine as the grading's: the map's own samples (not priced).
                Terraformer.Deposit(map, area, xz => Strip(xz, map.HeightAt(xz)) - map.HeightAt(xz));
            }

            // They run up to the back of each abutment, as the road's own did (#1765).
            float3[] beside = profile;
            bool[] bridged = new bool[profile.Length], shut = new bool[profile.Length];
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            for (int k = 0; k < profile.Length; k++)
            {
                bridged[k] = KeptBridges.Covers(spans, k / (float)(profile.Length - 1));
                shut[k] = closed[k] && !bridged[k];
            }

            RoadGrading.BankToAbutments(ref beside, ref bridged, ref shut);
            if (apply)
            {
                OpenSquare.Simulation.Utilities.WaterworksSession.Current?.RemoveRoadWalls(RoadId(em, segment), forget: false);
                structures += BuildRoadWalls(em, segment, map, beside, bridged, shut, newHalfWidth, context, Held);
            }
            else
            {
                structures += new RoadGrading.StructureResult
                {
                    Cost = RoadGrading.RoadWalls(map, beside, bridged, shut, newHalfWidth, context, 0, apply: false, groundAt: Held) / 100.0,
                };
            }
        }

        /// <summary>
        /// Signs segments at new speed limits, m/s (issue #734): only the limit
        /// changes, so there is no grading and no roadworks, and the network is
        /// rebuilt once for all of them.
        /// </summary>
        public static void SetSpeedLimits(EntityManager em, IReadOnlyList<(Entity segment, float limit)> changes)
        {
            var touched = new HashSet<Entity>();
            foreach ((Entity segment, float limit) in changes)
            {
                CrossSection section = SegmentCrossSection.Read(em, segment).WithSpeedLimit(limit); // lanes signed lower keep theirs (#923)
                SegmentCrossSection.Write(em, segment, section);
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                touched.Add(data.Start);
                touched.Add(data.End);
            }

            if (touched.Count > 0) Commit(em, touched);
        }

        /// <summary>
        /// Signs railway track at a speed restriction, or lifts it (#1002,
        /// <see cref="TrackRestrictions.With"/>): only signs change, so nothing is
        /// built, graded or paid; the lanes are made again at both ends.
        /// </summary>
        public static void SetTrackRestrictions(EntityManager em, IReadOnlyList<(Entity segment, float kmh)> changes)
        {
            var touched = new HashSet<Entity>();
            foreach ((Entity segment, float kmh) in changes)
            {
                // Already on a step of the units it was asked in (#1002): signed as it is.
                SegmentCrossSection.Write(em, segment, TrackRestrictions.Signed(SegmentCrossSection.Read(em, segment), kmh));
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                touched.Add(data.Start);
                touched.Add(data.End);
            }

            if (touched.Count > 0) Commit(em, touched);
        }

        /// <summary>
        /// Grades the ground for a segment as its vertical mode says, and prices
        /// <paramref name="structureWidth"/> metres of viaduct deck where it is elevated.
        /// </summary>
        static void GradeSegment(EntityManager em, Entity segment, float halfWidth, float structureWidth, TerraformContext context,
            ref TerraformResult grading, ref RoadGrading.StructureResult structures, BridgeWish bridge = default, bool newRoad = false,
            bool walls = false, bool apply = true, (bool start, bool end) atBridge = default, HillOverMouth[] hills = null)
        {
            // Not applied (a rebuild's bill, issue #886): worked out on a copy, nothing built, graded or written.
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            if (data.Vertical != RoadVerticalMode.FollowTerrain)
            {
                // The road rises evenly between its ends: a cubic whose control points are evenly spaced in height.
                float h0 = data.Curve.A.y, h1 = data.Curve.D.y;
                data.Curve.B.y = math.lerp(h0, h1, 1f / 3f);
                data.Curve.C.y = math.lerp(h0, h1, 2f / 3f);
                if (apply) em.SetComponentData(segment, data);
            }

            if (!MapSession.HasMap)
            {
                return;
            }

            TerrainMap map = MapSession.Current;
            hills ??= HillsNear(em, data.Curve.BoundsXZ());
            TerraformResult result;
            if (data.Vertical == RoadVerticalMode.FollowTerrain)
            {
                if (walls)
                {
                    // Retaining walls instead of slopes (#571), from the ground before it is graded, along the profile Grade works out.
                    float3[] planned = RoadGrading.Profile(map, data.Curve, Position(em, data.Start).y, Position(em, data.End).y);
                    structures += apply
                        ? BuildRoadWalls(em, segment, map, planned, null, null, halfWidth, context)
                        : new RoadGrading.StructureResult { Cost = RoadGrading.RoadWalls(map, planned, null, null, halfWidth, context, 0, apply: false) / 100.0 };
                }

                result = RoadGrading.Grade(map, data, halfWidth, Position(em, data.Start).y, Position(em, data.End).y, context, out float3[] profile, walls, apply, hills);

                // The curve runs as near the profile as a cubic can (#1329).
                data.Curve = SurfaceFit.Heights(data.Curve, profile);
                if (apply) em.SetComponentData(segment, data);
            }
            else
            {
                float3[] profile = RoadGrading.CurveProfile(data.Curve);
                bool[] tunnel = data.Vertical.Tunnels()
                    ? UndergroundTunnels.InTunnel(em, segment, map, profile)
                    : null;
                bool[] structure = null;
                if (Bridged(data.Vertical))
                {
                    // A new road gets its bridges designed and kept; a widened one keeps its piers and pays for the extra deck.
                    // Nothing on the ground is in a tunnel's way (#1001).
                    RoadGrading.StructureResult price;
                    structure = newRoad
                        ? BuildBridges(em, segment, map, profile, halfWidth, bridge, context, out price, tunnel)
                        : WidenBridges(em, segment, map, profile, structureWidth, bridge.Loads, context, out price);
                    structures += price;
                }

                List<BridgeSpan> spans = structure != null ? SpansOf(em, segment, profile) : null;
                RoadGrading.BankToAbutments(ref profile, ref structure, ref tunnel); // #1765
                if (walls)
                {
                    structures += apply
                        ? BuildRoadWalls(em, segment, map, profile, structure, tunnel, halfWidth, context)
                        : new RoadGrading.StructureResult { Cost = RoadGrading.RoadWalls(map, profile, structure, tunnel, halfWidth, context, 0, apply: false) / 100.0 };
                }

                float[] depths = structure != null ? RoadGrading.StructureDepths(profile, spans) : null;
                RoadGrading.StopAtBridges(ref profile, ref structure, ref tunnel, ref depths, atBridge.start, atBridge.end); // #1765
                result = RoadGrading.GradeOutsideTunnels(map, profile, structure, tunnel, halfWidth, context, apply: apply, walls: walls, depths: depths, hills: hills);
            }

            grading.Volume += result.Volume;
            grading.Cost += result.Cost;
            grading.Cut += result.Cut;
            grading.Fill += result.Fill;
            grading.Applied |= result.Applied;
        }

        /// <summary>Whether another road's bridge starts right at <paramref name="node"/>, where <paramref name="segment"/> ends (#1765).</summary>
        static bool BridgeGoesOn(EntityManager em, Entity node, Entity segment)
        {
            if (node == Entity.Null || !em.HasBuffer<NodeSegment>(node)) return false;
            foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (arm.Segment == segment || !em.Exists(arm.Segment) || !em.HasBuffer<RoadBridgeSpan>(arm.Segment)) continue;
                bool starts = em.GetComponentData<RoadSegment>(arm.Segment).Start == node;
                foreach (RoadBridgeSpan s in em.GetBuffer<RoadBridgeSpan>(arm.Segment, isReadOnly: true))
                {
                    if (starts ? s.T0 < 0.002f : s.T1 > 0.998f) return true;
                }
            }

            return false;
        }

        /// <summary>Builds a road's retaining walls (issue #571, <see cref="RoadGrading.RoadWalls"/>) and prices them as its structures.</summary>
        static RoadGrading.StructureResult BuildRoadWalls(EntityManager em, Entity segment, TerrainMap map, float3[] profile, bool[] structure, bool[] tunnel, float halfWidth,
            TerraformContext context, System.Func<float, float, float> groundAt = null)
        {
            long now = 0;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<OpenSquare.Core.SimClock>()))
            {
                if (q.CalculateEntityCount() == 1) now = q.GetSingleton<OpenSquare.Core.SimClock>().CalendarMs;
            }

            ulong id = RoadId(em, segment);
            long cents = RoadGrading.RoadWalls(map, profile, structure, tunnel, halfWidth, context, now, apply: true, roadId: id, groundAt: groundAt);
            OpenSquare.Simulation.Utilities.WaterworksSession.Current?.MarkWalledRoad(id, true);
            return new RoadGrading.StructureResult { Cost = cents / 100.0, Walls = cents / 100.0 };
        }

        /// <summary>A segment's persistent id, which its walls (#571) are kept under; 0 for none.</summary>
        static ulong RoadId(EntityManager em, Entity segment) =>
            em.Exists(segment) && em.HasComponent<PersistentId>(segment) ? em.GetComponentData<PersistentId>(segment).Value : 0;

        /// <summary>Whether a segment was built with retaining walls instead of slopes (#571).</summary>
        public static bool IsWalled(EntityManager em, Entity segment) =>
            OpenSquare.Simulation.Utilities.WaterworksSession.Current?.IsWalledRoad(RoadId(em, segment)) == true;

        /// <summary>
        /// A segment going (removed, bulldozed, its pieces taken by a split
        /// already): its walls come down with it (#571). The refund is the
        /// command's (<see cref="OpenSquare.Simulation.Utilities.WaterworksSession.RoadWallDemolitionCents"/>).
        /// </summary>
        static void RemoveRoadWalls(EntityManager em, Entity segment)
        {
            OpenSquare.Simulation.Utilities.WaterworksSession.Current?.RemoveRoadWalls(RoadId(em, segment), forget: true);
        }

        /// <summary>A segment split into two pieces: its walls go to the piece nearest each part of them (#571).</summary>
        static void SplitRoadWalls(EntityManager em, ulong oldId, Entity leftSegment, Entity rightSegment)
        {
            Waterworks works = OpenSquare.Simulation.Utilities.WaterworksSession.Current;
            if (works == null || oldId == 0 || (!works.IsWalledRoad(oldId) && works.RoadWallsOf(oldId).Count == 0)) return;
            ulong left = RoadId(em, leftSegment), right = RoadId(em, rightSegment);
            Bezier3 a = em.GetComponentData<RoadSegment>(leftSegment).Curve, b = em.GetComponentData<RoadSegment>(rightSegment).Curve;
            works.SplitRoadWalls(oldId, new[] { left, right }, (x, z) =>
            {
                var p = new float3(x, 0f, z);
                return a.DistanceXZ(p) <= b.DistanceXZ(p) ? left : right;
            });
        }

        /// <summary>Adds the underground owner id (<see cref="UndergroundIndex.OwnerId"/>) of every segment that ends at a node.</summary>
        static void AddSegmentsAt(EntityManager em, Entity node, HashSet<long> into)
        {
            if (node == Entity.Null)
            {
                return;
            }

            UndergroundTunnels.ExemptRingAt(em, node, into);
            if (Indexed(em) && em.HasBuffer<NodeSegment>(node))
            {
                // The node's own list of segments: the same set, without a scan (issue #566).
                foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                {
                    into.Add(UndergroundIndex.OwnerId(em, s.Segment));
                }

                return;
            }

            using var query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i].Start == node || segments[i].End == node)
                {
                    into.Add(UndergroundIndex.OwnerId(em, entities[i]));
                }
            }
        }

        /// <summary>Removes the segment closest to p within radius. Nodes left with no road are removed too.</summary>
        public static bool Bulldoze(EntityManager em, float3 p, float radius)
        {
            Entity segment = FindSegment(em, p, radius, out _);
            if (segment == Entity.Null)
            {
                return false;
            }

            // Track beside a drawn platform goes only once the platform has (#1388, A8).
            if ((Stations.PlatformGuard.RemovalRefusal(em, segment) ?? Freight.FreightGuard.RemovalRefusal(em, segment)) != null)
            {
                return false;
            }

            var touched = new HashSet<Entity>();
            RemoveSegment(em, segment, touched, removeOrphanNodes: true);
            Commit(em, touched);
            return true;
        }

        /// <summary>
        /// Removes one segment by force (a reservoir's water reaching it, issue #399; the ground giving way). Nodes left with
        /// no road are removed too. False when it is gone already. Drawn platforms beside it go with it, with a notice naming
        /// their stations (#1388); an edit the player makes asks <see cref="Stations.PlatformGuard.RemovalRefusal"/> first.
        /// </summary>
        public static bool Bulldoze(EntityManager em, Entity segment)
        {
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return false;
            Stations.PlatformGuard.NoticeForcedRemoval(em, segment);
            Freight.FreightGuard.NoticeForcedRemoval(em, segment); // #1363
            var touched = new HashSet<Entity>();
            RemoveSegment(em, segment, touched, removeOrphanNodes: true);
            Commit(em, touched);
            return true;
        }

        /// <summary>
        /// The node at p: an existing node within <paramref name="radius"/>, or a new one
        /// splitting the nearest segment there (both pieces keep its cross-section).
        /// Entity.Null when there is no road. Used to put a toll or a crossing along a road.
        /// </summary>
        public static Entity NodeAt(EntityManager em, float3 p, float radius)
        {
            Entity node = FindNode(em, p, radius);
            if (node != Entity.Null)
            {
                return node;
            }

            Entity segment = FindSegment(em, p, radius, out float t);
            if (segment == Entity.Null)
            {
                return Entity.Null;
            }

            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            float along = t * data.Length;
            if (along < RoadSpec.MinSegmentLength)
            {
                return data.Start;
            }

            if (data.Length - along < RoadSpec.MinSegmentLength)
            {
                return data.End;
            }

            // No toll or crossing put on a drawn platform's stretch (#1388, A7).
            if ((Stations.PlatformGuard.SplitRefusal(em, segment, t) ?? Freight.FreightGuard.SplitRefusal(em, segment, t) ?? UndergroundTunnels.DeckSplitRefusal(em, segment) ?? BridgeSplitRefusal(em, segment, t)) != null)
            {
                return Entity.Null;
            }

            var touched = new HashSet<Entity>();
            node = SplitSegment(em, segment, t, touched);
            Commit(em, touched);
            return node;
        }

        /// <summary>Marks a node as changed (new version), so the lane network and views rebuild.</summary>
        public static void Touch(EntityManager em, Entity node) => Commit(em, new HashSet<Entity> { node });

        /// <summary>Marks these nodes as changed in one go (ground that moved under them, #838), so the lane network and views rebuild.</summary>
        public static void Touch(EntityManager em, HashSet<Entity> nodes) => Commit(em, nodes);

        /// <summary>The segment joining two nodes, or Entity.Null.</summary>
        public static Entity SegmentBetween(EntityManager em, Entity a, Entity b)
        {
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(a);
            for (int i = 0; i < buffer.Length; i++)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(buffer[i].Segment);
                if ((s.Start == a && s.End == b) || (s.Start == b && s.End == a))
                {
                    return buffer[i].Segment;
                }
            }

            return Entity.Null;
        }

        // ---------------------------------------------------------------- internals

        /// <summary>
        /// Whether the nodes are already joined by a segment along (nearly) the same
        /// path and the same way (#1248). Two different roads between the same nodes, such as a
        /// straight one and a curve, are allowed; so are the two carriageways of a motorway, or a link
        /// running beside one, which are one-way roads running opposite ways: a one-way piece is a
        /// duplicate only of a segment running the same way.
        /// </summary>
        static bool DuplicateOf(EntityManager em, Entity a, Entity b, in Bezier3 piece, CrossSection section)
        {
            float3 middle = piece.Position(0.5f);
            int pieceAlong = TravelAlong(section);
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(a);
            for (int i = 0; i < buffer.Length; i++)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(buffer[i].Segment);
                bool sameEnds = (s.Start == a && s.End == b) || (s.Start == b && s.End == a);
                if (sameEnds && Bezier3.DistanceSqXZ(s.Curve.Position(0.5f), middle) < RoadSpec.HalfWidth * RoadSpec.HalfWidth)
                {
                    // Along the piece's own way: a segment drawn from b to a runs the other way round.
                    int existing = TravelAlong(em, buffer[i].Segment) * (s.Start == a ? 1 : -1);
                    if (ImportJoinRules.SameDirection(pieceAlong, existing))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Which way a cross-section's traffic runs along its road (<see cref="ImportJoinRules.TravelAlong"/>).</summary>
        static int TravelAlong(CrossSection section)
        {
            int forward = 0, backward = 0;
            if (section != null)
            {
                foreach (LaneSpec lane in section.Lanes)
                {
                    CountLane(lane, ref forward, ref backward);
                }
            }

            return ImportJoinRules.TravelAlong(forward, backward);
        }

        static int TravelAlong(EntityManager em, Entity segment)
        {
            int forward = 0, backward = 0;
            if (em.HasBuffer<SegmentLane>(segment))
            {
                DynamicBuffer<SegmentLane> lanes = em.GetBuffer<SegmentLane>(segment, isReadOnly: true);
                for (int i = 0; i < lanes.Length; i++)
                {
                    CountLane(lanes[i].Lane, ref forward, ref backward);
                }
            }

            return ImportJoinRules.TravelAlong(forward, backward);
        }

        static void CountLane(in LaneSpec lane, ref int forward, ref int backward)
        {
            if (!ImportJoinRules.CarriesTraffic(lane.Type)) return;
            if (lane.Direction == LaneDirection.Forward) forward++;
            else if (lane.Direction == LaneDirection.Backward) backward++;
            else
            {
                forward++;
                backward++;
            }
        }

        static float3 Position(EntityManager em, Entity node) => em.GetComponentData<RoadNode>(node).Position;

        static Entity ResolveEndpoint(EntityManager em, float3 p, HashSet<Entity> touched, float elevation = 0f, float drawnHeight = 0f, float? chosen = null)
        {
            // The level the new end stands at: a landmark's deck is joined there only at that level (#591).
            float level = OnGround(p).y + elevation;
            Entity node = FindJoinableNode(em, new float3(p.x, drawnHeight, p.z), s_EndpointSnap, level, chosen);
            if (node != Entity.Null)
            {
                return node;
            }

            Entity segment = FindJoinableSegment(em, p, s_EndpointSnap, level, out float t, chosen);
            if (segment != Entity.Null)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float along = t * data.Length;
                if (along < s_EndpointSnap)
                {
                    return data.Start;
                }

                if (data.Length - along < s_EndpointSnap)
                {
                    return data.End;
                }

                return SplitSegment(em, segment, t, touched);
            }

            node = CreateNode(em, OnGround(p) + new float3(0f, elevation, 0f));
            touched.Add(node);
            return node;
        }

        static List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> CollectCrossings(
            EntityManager em, in Bezier3 curve, float length, Entity startNode, Entity endNode)
        {
            var result = new List<(Entity, float, float, float3)>();
            var found = new List<RoadGeometry.Crossing>();
            Bezier3 road = curve; // an in parameter cannot be used by the local function

            void Cross(Entity other, in RoadSegment data)
            {
                if (s_AsIfGone.Contains(other)) return;   // #1765
                found.Clear();
                RoadGeometry.FindCrossings(road, length, data.Curve, data.Length, found);
                foreach (RoadGeometry.Crossing c in found)
                {
                    // Crossings at the new road's own ends are already joined.
                    if (Bezier3.DistanceSqXZ(c.Point, road.A) < RoadSpec.SnapRadius * RoadSpec.SnapRadius ||
                        Bezier3.DistanceSqXZ(c.Point, road.D) < RoadSpec.SnapRadius * RoadSpec.SnapRadius)
                    {
                        continue;
                    }

                    result.Add((other, c.TB, c.TA, c.Point));
                }
            }

            if (Indexed(em))
            {
                // The spatial index (issue #566): only segments whose bounds meet the road's (FindCrossings tests no others).
                float4 bounds = curve.BoundsXZ();
                var near = new List<int>();
                s_SegmentGrid.Query(bounds.x - IndexPad, bounds.y - IndexPad, bounds.z + IndexPad, bounds.w + IndexPad, near);
                foreach (int key in near)
                {
                    Entity e = s_SegmentOf[key];
                    if (em.Exists(e) && em.HasComponent<RoadSegment>(e)) Cross(e, em.GetComponentData<RoadSegment>(e));
                }
            }
            else
            {
                using var query = em.CreateEntityQuery(typeof(RoadSegment));
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
                for (int i = 0; i < segments.Length; i++)
                {
                    Cross(entities[i], segments[i]);
                }
            }

            // Split each existing segment from its far end backwards, so a segment
            // crossed twice still has valid parameters for the second split; then
            // along the new road, so the order never depends on the order searched.
            // Segments in persistent-id order (#1017): each split takes new ids in
            // this order, so it must be the same on every machine.
            result.Sort((x, y) =>
            {
                int bySegment = CompareOrder(em, x.Item1, y.Item1);
                if (bySegment != 0) return bySegment;
                int along = y.Item2.CompareTo(x.Item2);
                return along != 0 ? along : x.Item3.CompareTo(y.Item3);
            });
            return result;
        }

        static Entity JoinAtCrossing(EntityManager em, Entity segment, float t, float3 point,
            List<(float t, Entity node)> stops, HashSet<Entity> touched)
        {
            // The level the new road joins the crossed one at: that road's height there. A node within reach at another
            // level (a flyover near a gore, a ramp's far end) is not this junction (#1248); with no segment to read it from, any node is.
            float level = em.Exists(segment) && em.HasComponent<RoadSegment>(segment)
                ? RoadHeight(em, segment, em.GetComponentData<RoadSegment>(segment), t)
                : float.NaN;

            // Another crossing (for example the four arms of an existing junction)
            // may already have made a node here.
            foreach ((float _, Entity node) in stops)
            {
                if (JoinsAt(em, node, point, level))
                {
                    return node;
                }
            }

            if (!em.Exists(segment))
            {
                // Split earlier in this build; find the piece that holds the point now.
                segment = FindSegment(em, point, 1f, out t);
                if (segment == Entity.Null)
                {
                    Entity lone = CreateNode(em, OnGround(point));
                    touched.Add(lone);
                    return lone;
                }
            }

            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            level = RoadHeight(em, segment, data, t);
            if (JoinsAt(em, data.Start, point, level))
            {
                return data.Start;
            }

            if (JoinsAt(em, data.End, point, level))
            {
                return data.End;
            }

            return SplitSegment(em, segment, t, touched);
        }

        /// <summary>
        /// Whether a crossing at <paramref name="point"/> is tied into <paramref name="node"/>: within the junction merge
        /// radius, and at its level (any, when <paramref name="height"/> is not a number). A node closer than a segment may
        /// be short is joined at any level, as a piece that short cannot stand.
        /// </summary>
        static bool JoinsAt(EntityManager em, Entity node, float3 point, float height)
        {
            float d2 = Bezier3.DistanceSqXZ(Position(em, node), point);
            if (d2 >= RoadSpec.JunctionMergeRadius * RoadSpec.JunctionMergeRadius) return false;
            return d2 < RoadSpec.MinSegmentLength * RoadSpec.MinSegmentLength || float.IsNaN(height) ||
                   ImportJoinRules.SameLevel(Position(em, node).y, height, RoadEngineering.JoinTolerance);
        }

        /// <summary>
        /// The height of a road's surface at t (#1329): the ground's where the road follows the terrain, which its curve
        /// only comes near; its curve's on a deck, in a tunnel, over water and with no map.
        /// </summary>
        static float RoadHeight(EntityManager em, Entity segment, in RoadSegment data, float t)
        {
            float3 p = data.Curve.Position(t);
            return LiesOnGround(em, segment, data, p) ? MapSession.Current.HeightAt(p.xz) : p.y;
        }

        static bool LiesOnGround(EntityManager em, Entity segment, in RoadSegment data, float3 p) =>
            data.Vertical == RoadVerticalMode.FollowTerrain && MapSession.HasMap && !em.HasComponent<LandmarkDeck>(segment) && !MapSession.Current.IsWater(p.xz);

        /// <summary>A curve between two nodes on the ground, its inner heights fitted to the ground between them (<see cref="SurfaceFit"/>).</summary>
        static Bezier3 FitToGround(in Bezier3 curve)
        {
            float3[] ground = RoadGrading.CurveProfile(curve);
            for (int k = 1; k + 1 < ground.Length; k++) ground[k].y = MapSession.Current.HeightAt(ground[k].xz);
            return SurfaceFit.Heights(curve, ground);
        }

        /// <summary>Height of the ground for a new free-standing node, or 0 with no map.</summary>
        static float3 OnGround(float3 p) => new float3(p.x, MapSession.HasMap ? MapSession.Current.HeightAt(p.xz) : 0f, p.z);

        static Entity CreateNode(EntityManager em, float3 position)
        {
            Entity node = em.CreateEntity(typeof(RoadNode), typeof(NodeSegment), typeof(JunctionOutline), typeof(PersistentId));
            em.SetComponentData(node, new RoadNode { Position = position });
            em.SetComponentData(node, new PersistentId { Value = PersistentIds.Take(em) });
            if (Indexed(em)) IndexNode(node, position);
            return node;
        }

        static Entity CreateSegment(EntityManager em, Entity start, Entity end, Bezier3 curve, CrossSection section,
            RoadVerticalMode vertical = RoadVerticalMode.FollowTerrain)
        {
            Entity segment = em.CreateEntity(typeof(RoadSegment), typeof(PersistentId));
            em.SetComponentData(segment, new PersistentId { Value = PersistentIds.Take(em) });
            em.SetComponentData(segment, new RoadSegment
            {
                Start = start,
                End = end,
                Curve = curve,
                Length = curve.Length(),
                Vertical = vertical,
            });
            SegmentCrossSection.Write(em, segment, section);
            if (TryNow(em, out long now))
            {
                em.AddComponentData(segment, new RoadBuilt { CalendarMs = now });
            }

            em.GetBuffer<NodeSegment>(start).Add(new NodeSegment { Segment = segment });
            em.GetBuffer<NodeSegment>(end).Add(new NodeSegment { Segment = segment });
            if (Indexed(em)) IndexSegment(segment, curve);
            return segment;
        }

        /// <summary>The calendar time now, when the world has a clock.</summary>
        static bool TryNow(EntityManager em, out long calendarMs)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() == 1)
            {
                calendarMs = q.GetSingleton<SimClock>().CalendarMs;
                return true;
            }

            calendarMs = 0;
            return false;
        }

        /// <summary>Splits a segment at t with a new node; returns the node.</summary>
        static Entity SplitSegment(EntityManager em, Entity segment, float t, HashSet<Entity> touched)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            data.Curve.Split(t, out Bezier3 left, out Bezier3 right);
            // The new node of a road on the ground stands on the ground, not at its curve's height metres off it (#1329).
            // One in a tunnel or on a deck keeps its curve: a rounding error must not pull its pieces up to the ground (#1679).
            float onRoad = RoadHeight(em, segment, data, t);
            if (onRoad != left.D.y && LiesOnGround(em, segment, data, left.D))
            {
                left.D.y = right.A.y = onRoad;
                left = FitToGround(left);
                right = FitToGround(right);
            }

            // Both pieces keep the road's lanes and utility lines; splits keep its direction.
            CrossSection section = SegmentCrossSection.Read(em, segment);
            bool dated = em.HasComponent<RoadBuilt>(segment);
            RoadBuilt built = dated ? em.GetComponentData<RoadBuilt>(segment) : default;

            List<RoadBridgeSpan> bridges = ReadBridgeSpans(em, segment);
            List<RoadBridgePier> bridgePiers = ReadBridgePiers(em, segment);
            List<Stations.StationEditor.Taken> platforms = Stations.StationEditor.TakeFrom(em, segment);   // #1388: they go to the pieces
            Freight.FreightTaken freight = Freight.FreightEditor.TakeFrom(em, segment);   // #1363: so do its freight role and loading places
            List<Transport.TransportEditor.TakenStreetStop> streetStops = Transport.TransportEditor.TakeStreetStops(em, segment);   // #1401: drawn street stops too
            bool tunnelled = em.HasComponent<RoadTunnel>(segment);
            RoadTunnel tunnel = tunnelled ? em.GetComponentData<RoadTunnel>(segment) : default;
            TunnelRunning running = em.HasComponent<TunnelRunning>(segment) ? em.GetComponentData<TunnelRunning>(segment) : default; // #1679
            bool underWorks = em.HasComponent<RoadWorks>(segment);
            RoadWorks works = underWorks ? em.GetComponentData<RoadWorks>(segment) : default;
            bool carried = em.HasComponent<SharedStructure>(segment);
            SharedStructure share = carried ? em.GetComponentData<SharedStructure>(segment) : default;
            Underground.PathTunnelHours? pathHours = em.HasComponent<Underground.PathTunnelHours>(segment) ? em.GetComponentData<Underground.PathTunnelHours>(segment) : (Underground.PathTunnelHours?)null; // #1679
            bool filtered = em.HasComponent<RoadModalFilter>(segment);
            RoadModalFilter filter = filtered ? em.GetComponentData<RoadModalFilter>(segment) : default;
            List<LaneControlEntry> controls = LaneControlEditor.Get(em, segment); // #926: both pieces keep its reversible lanes or turns
            Core.Traffic.LorryBan lorries = MapSession.HasMap ? MapSession.Current.LorryBans.OfRoad(LaneNetworkSystem.SegmentKey(em, segment)) : Core.Traffic.LorryBan.None; // #736
            string name = StreetNameEditor.Get(em, segment); // #566: both pieces keep the street's name
            uint street = StreetEditor.StreetOf(em, segment); // #627: and stay on its street
            bool landmark = em.HasComponent<LandmarkDeck>(segment);   // #591: both pieces stay the landmark's deck
            LandmarkDeck owner = landmark ? em.GetComponentData<LandmarkDeck>(segment) : default;
            TrafficSides sides = SegmentSides.Of(em, segment);   // #1729: and traffic keeps to the same sides on them

            Entity node = CreateNode(em, left.D);
            if (s_NewSupports != null && NewSupport(bridges, t, data.Length)) s_NewSupports.Add(node); // #1765
            ulong oldId = RoadId(em, segment);
            var walls = OpenSquare.Simulation.Utilities.WaterworksSession.Current;
            List<WaterWall> keptWalls = walls?.RoadWallsOf(oldId);
            bool walled = walls != null && walls.IsWalledRoad(oldId);
            foreach (WaterWall kept in keptWalls ?? new List<WaterWall>()) kept.RoadId = 0;   // kept from RemoveSegment: they go to the pieces (#571)
            RemoveSegment(em, segment, touched, removeOrphanNodes: false);
            Entity leftSegment = CreateSegment(em, data.Start, node, left, section, data.Vertical);
            Entity rightSegment = CreateSegment(em, node, data.End, right, section, data.Vertical);
            if (keptWalls != null && (walled || keptWalls.Count > 0))
            {
                foreach (WaterWall kept in keptWalls) kept.RoadId = oldId;
                walls.MarkWalledRoad(oldId, walled);
                SplitRoadWalls(em, oldId, leftSegment, rightSegment);
            }
            SplitBridges(em, bridges, t, leftSegment, rightSegment);
            CopyPiers(em, bridgePiers, 0f, t, leftSegment);
            CopyPiers(em, bridgePiers, t, 1f, rightSegment);
            BridgeOperations.CarryOver(segment, leftSegment);   // #1765: a new junction does not make a bridge new
            BridgeOperations.CarryOver(segment, rightSegment);
            if (platforms.Count > 0)
            {
                // Drawn platforms (#1388): their stretches move onto the pieces, as bridge spans do.
                var arc = new ArcLength(data.Curve);
                Stations.StationEditor.CarryOverSplit(em, platforms, arc.DistanceAt(t), arc.Length,
                    leftSegment, new ArcLength(left).Length, rightSegment, new ArcLength(right).Length);
            }

            if (freight != null)
            {
                var arc = new ArcLength(data.Curve);
                Freight.FreightEditor.CarryOverSplit(em, freight, arc.DistanceAt(t), arc.Length,
                    leftSegment, new ArcLength(left).Length, rightSegment, new ArcLength(right).Length);
            }

            if (streetStops.Count > 0)
            {
                // Drawn street stops (#1401): their stretches move onto the pieces, as drawn platforms do.
                var arc = new ArcLength(data.Curve);
                Transport.TransportEditor.CarryOverStreetStops(em, streetStops, arc.DistanceAt(t), arc.Length,
                    leftSegment, new ArcLength(left).Length, rightSegment, new ArcLength(right).Length);
            }

            if (tunnelled)
            {
                SplitTunnel(em, tunnel, left.Length(), right.Length(), leftSegment, rightSegment);
                if (pathHours is Underground.PathTunnelHours hours)
                {
                    em.AddComponentData(leftSegment, hours);
                    em.AddComponentData(rightSegment, hours);
                }

                running.Split(em, left.Length(), right.Length(), leftSegment, rightSegment); // #1679
            }

            CarrySharedStructure(em, segment, carried, share, leftSegment, rightSegment);   // #34
            StreetNameEditor.Carry(em, name, street, leftSegment, rightSegment);
            if (filtered)
            {
                ModalFilterEditor.CarryOverSplit(em, filter, leftSegment, rightSegment); // #168: each end's filter stays at its end
            }

            LaneControlEditor.CarryOverSplit(em, controls, leftSegment, rightSegment);
            JunctionEditor.CarryOverSplit(em, segment, data, section, controls, leftSegment, rightSegment); // #1626: the junctions at its ends keep what was set there

            foreach (Entity piece in new[] { leftSegment, rightSegment })
            {
                // The pieces are as old as the road they came from, and under its works until they end.
                if (dated) em.SetComponentData(piece, built);
                else if (em.HasComponent<RoadBuilt>(piece)) em.RemoveComponent<RoadBuilt>(piece);
                if (underWorks) em.AddComponentData(piece, works);
                if (landmark) em.AddComponentData(piece, owner);
                SegmentSides.Set(em, piece, sides);
                if (lorries != Core.Traffic.LorryBan.None) MapSession.Current.LorryBans.SetRoad(LaneNetworkSystem.SegmentKey(em, piece), lorries); // #736: a lorry route or ban runs on past a new junction
            }
            touched.Add(node);
            touched.Add(data.Start);
            touched.Add(data.End);
            return node;
        }

        /// <summary>
        /// The tunnel stretch a piece of a new road (curve parameters t0 to t1) is
        /// part of: the one covering at least half of it, or -1 for an approach.
        /// </summary>
        static int StretchOf(List<RoadPlan.TunnelStretch> stretches, float t0, float t1)
        {
            for (int i = 0; i < stretches.Count; i++)
            {
                if (Overlap(stretches[i], t0, t1) * 2f >= t1 - t0)
                {
                    return i;
                }
            }

            return -1;
        }

        static float Overlap(in RoadPlan.TunnelStretch s, float t0, float t1) => math.max(0f, math.min(s.To, t1) - math.max(s.From, t0));

        /// <summary>
        /// Both pieces of a split tunnelled segment stay tunnelled, dug the same
        /// way; its upkeep and electric load are shared by length, adding up to
        /// the whole.
        /// </summary>
        static void SplitTunnel(EntityManager em, RoadTunnel tunnel, float leftLength, float rightLength, Entity left, Entity right)
        {
            float total = leftLength + rightLength;
            double share = total > 1e-3f ? leftLength / total : 0.5;
            em.AddComponentData(left, tunnel.Part(0.0, share));
            em.AddComponentData(right, tunnel.Part(share, 1.0));
        }

        /// <summary>Whether another tunnelled segment meets this one at the node: the tunnel does not open there.</summary>
        static bool JoinsTunnel(EntityManager em, Entity node, Entity segment)
        {
            if (!em.HasBuffer<NodeSegment>(node)) return false;
            foreach (NodeSegment at in em.GetBuffer<NodeSegment>(node, true))
            {
                if (at.Segment != segment && em.HasComponent<RoadTunnel>(at.Segment)) return true;
            }

            return false;
        }

        static void RemoveSegment(EntityManager em, Entity segment, HashSet<Entity> touched, bool removeOrphanNodes)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            foreach (Entity node in new[] { data.Start, data.End })
            {
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node);
                for (int i = buffer.Length - 1; i >= 0; i--)
                {
                    if (buffer[i].Segment == segment)
                    {
                        buffer.RemoveAt(i);
                    }
                }

                touched.Add(node);
            }

            bool indexed = Indexed(em);
            if (indexed) Unindex(s_SegmentGrid, s_SegmentOf, segment);
            RemoveRoadWalls(em, segment);   // its retaining walls come down with it (#571)
            Stations.StationEditor.SegmentGone(em, segment);   // drawn platforms left beside it go with it (#1388)
            Freight.FreightEditor.SegmentGone(em, segment);   // and loading places (#1363)
            Transport.TransportEditor.StreetStopsGone(em, segment);   // drawn street stops on it are old street stops again (#1401, #1404)
            em.DestroyEntity(segment);

            if (removeOrphanNodes)
            {
                foreach (Entity node in new[] { data.Start, data.End })
                {
                    if (em.Exists(node) && em.GetBuffer<NodeSegment>(node).Length == 0)
                    {
                        if (indexed) Unindex(s_NodeGrid, s_NodeOf, node);
                        em.DestroyEntity(node);
                    }
                }
            }
        }

        /// <summary>Recomputes junction trims at every touched node and bumps revisions.</summary>
        static void Commit(EntityManager em, HashSet<Entity> touched)
        {
            Entity networkEntity = GetOrCreateNetwork(em);
            RoadNetwork network = em.GetComponentData<RoadNetwork>(networkEntity);
            network.Version++;
            em.SetComponentData(networkEntity, network);
            uint version = network.Version;

            var arms = new List<IntersectionGeometry.Arm>();
            var segments = new List<Entity>();

            AddShortTramNeighbours(em, touched); // what their short tram streets may be cut back depends on these nodes too (#1290)

            // Sorted so the result never depends on HashSet ordering, nor on entity indices (#1017).
            var nodes = new List<Entity>(touched);
            nodes.Sort((a, b) => CompareOrder(em, a, b));

            foreach (Entity node in nodes)
            {
                if (!em.Exists(node))
                {
                    continue;
                }

                ArmsAt(em, node, arms, segments);
                KeepFarRoom(em, node, arms, segments); // a short tram street is cut back at both ends (#1290, RoadNetworkEditor.TramRoom.cs)
                IntersectionGeometry.Result shape = IntersectionGeometry.Compute(arms);

                for (int i = 0; i < segments.Count; i++)
                {
                    RoadSegment data = em.GetComponentData<RoadSegment>(segments[i]);
                    if (data.Start == node)
                    {
                        data.StartTrim = shape.Trims[i];
                    }
                    else
                    {
                        data.EndTrim = shape.Trims[i];
                    }

                    data.Revision = version;
                    em.SetComponentData(segments[i], data);
                }

                DynamicBuffer<JunctionOutline> outline = em.HasBuffer<JunctionOutline>(node)
                    ? em.GetBuffer<JunctionOutline>(node)
                    : em.AddBuffer<JunctionOutline>(node);
                outline.Clear();
                foreach (float2 p in shape.Polygon)
                {
                    outline.Add(new JunctionOutline { Point = p });
                }

                RoadNode nodeData = em.GetComponentData<RoadNode>(node);
                nodeData.Revision = version;
                em.SetComponentData(node, nodeData);
            }
        }
    }
}
