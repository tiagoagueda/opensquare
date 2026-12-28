using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Bridges: what an elevated road passes over (water from the map, roads it
    /// crosses over, buildings under it), the bridge design for each piece of
    /// road (<see cref="BridgeDesigner"/>), the spans kept on each segment, and
    /// keeping new roads clear of existing piers.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>True for slope modes whose high parts go on bridges. (Becomes mode.Elevates() with tunnels.)</summary>
        static bool Bridged(RoadVerticalMode mode) => mode.Elevates();

        /// <summary>Whether a point of road stands in the air, high enough above the ground to be on a viaduct (#164).</summary>
        static bool Aloft(float3 p) =>
            ViaductRamps.Aloft(p.y, MapSession.HasMap ? MapSession.Current.HeightAt(p.xz) : 0f, BridgeRules.Current);

        /// <summary>
        /// A new free-standing end's height above the ground: only constant slopes
        /// leave the ground, and only modes that tunnel may start below it.
        /// </summary>
        static float EndElevation(RoadVerticalMode mode, float elevation) =>
            mode == RoadVerticalMode.FollowTerrain ? 0f
            : math.clamp(elevation, mode.Tunnels() ? -RoadShape.MaxDepth : 0f, RoadShape.MaxElevation);

        /// <summary>
        /// Designs the bridges of one piece of a planned road (between junctions),
        /// records the design on the plan and returns which profile points are on
        /// structures. A design with issues makes the plan invalid.
        /// <paramref name="inTunnel"/>: the profile points in a tunnel (null for none).
        /// </summary>
        static bool[] PlanBridges(EntityManager em, TerrainMap map, in Bezier3 piece, float3[] profile, CrossSection section, RoadPlan plan,
            BridgeEnds ends, bool[] inTunnel = null)
        {
            BridgeDesign design = DesignBridges(em, map, piece, profile, section.HalfWidth, plan.BridgeWish, Entity.Null, out BridgePath path, inTunnel, ends);
            design.RoadLength = path.Length;
            plan.Bridges.Add(design);
            if (!design.Valid && plan.Valid)
            {
                plan.Issue = RoadPlan.Problem.Bridge;
                plan.BridgeIssue = Worst(design);
            }

            return Flags(path, design);
        }

        /// <summary>What a new road asks of its bridges (#1765): the shape's design and piers, what the section carries, and the game's year (none in the editor, where anything can be built). An imported road keeps its height, so no bridge of it opens unless the map says so.</summary>
        static BridgeWish WishOf(EntityManager em, in RoadShape shape, CrossSection section, TerraformContext context) =>
            new BridgeWish(shape.Bridge, shape.BridgeForm, shape.Piers, BridgeTraffic.Of(section),
                context == TerraformContext.Game ? Utilities.UtilityEditor.GameYear(em) ?? 0 : 0) { MayOpen = !ImportsAsMapped };

        /// <summary>The issue to tell the player about: a design that cannot be used at all (#1765), else the biggest shortfall.</summary>
        static BridgeIssue Worst(BridgeDesign design)
        {
            BridgeIssue worst = design.Issues[0];
            foreach (BridgeIssue issue in design.Issues)
            {
                if (issue.Kind == BridgeIssueKind.WrongLoad || issue.Kind == BridgeIssueKind.TooEarly) return issue;
                if (issue.Short > worst.Short) worst = issue;
            }

            return worst;
        }

        static bool[] Flags(BridgePath path, BridgeDesign design)
        {
            var flags = new bool[path.Points.Length];
            for (int k = 0; k < flags.Length; k++)
            {
                flags[k] = design.OnStructure(path.Along[k]);
            }

            return flags;
        }

        /// <summary>Price of a design in a context: nothing in the scenario editor.</summary>
        static RoadGrading.StructureResult Priced(BridgeDesign design, TerraformContext context, double widthShare = 1.0) =>
            new RoadGrading.StructureResult
            {
                Length = design.Length,
                Cost = context == TerraformContext.Game ? design.Cost * widthShare : 0.0,
                Bridges = design.Quantities,
            };

        /// <summary>Yearly upkeep of new bridges for a way <paramref name="width"/> metres wide (#153), cents: each span's deck by its type.</summary>
        public static long BridgeUpkeepPerYearCents(IEnumerable<BridgeDesign> designs, float width)
        {
            long cents = 0;
            foreach (BridgeDesign design in designs)
            {
                foreach (BridgeStructure structure in design.Structures)
                {
                    foreach (BridgeSpan span in structure.Spans)
                    {
                        cents += BridgeUpkeep.Current.UpkeepPerYearCents(span.Type, span.Length * 2.0 * BridgeRules.Current.FormOf(span.Type, span.Form).HalfOf(width * 0.5f), 0.0, span.Form);
                    }
                }
            }

            return cents;
        }

        /// <summary>
        /// The bridges along a profile of <paramref name="curve"/>, avoiding the
        /// segment <paramref name="self"/> (when the road is already built).
        /// <paramref name="inTunnel"/> marks the profile points in a tunnel (null
        /// for none): what stands on the ground over them is not in the way (#1001).
        /// With <paramref name="ends"/> the deck is held against what lies under its whole width, its piers
        /// find places along a street, and those at its ends count (#1765); without, as roads were built before.
        /// </summary>
        static BridgeDesign DesignBridges(EntityManager em, TerrainMap map, in Bezier3 curve, float3[] profile, float halfWidth,
            in BridgeWish wish, Entity self, out BridgePath path, bool[] inTunnel = null, BridgeEnds? ends = null)
        {
            halfWidth = wish.DeckHalf(halfWidth, BridgeRules.Current);
            path = new BridgePath(profile);
            BridgeStation[] stations = path.Stations(map);
            if (ends == null || ImportsAsMapped)
            {
                return BridgeDesigner.Design(stations, Obstacles(em, curve, path, halfWidth, self, inTunnel), halfWidth * 2f, wish, BridgeRules.Current);
            }

            var near = new List<RoadNear>();
            List<Rect2> were = s_Footprints, footprints = s_Footprints = new List<Rect2>();
            List<BridgeObstacle> obstacles;
            try
            {
                obstacles = Obstacles(em, curve, path, halfWidth, self, inTunnel, near);
            }
            finally
            {
                s_Footprints = were;
            }

            var sites = new PierSites(path, map, halfWidth, BridgeDesigner.DeckOverPier(wish, BridgeRules.Current), inTunnel, near, obstacles, footprints);
            return BridgeDesigner.Design(stations, obstacles, halfWidth * 2f, wish, BridgeRules.Current, sites, ends, WaterUnder(s_Crossing, path));
        }

        /// <summary>
        /// What the road passes over besides water: roads and railways it crosses above (the
        /// clearance each needs, no pier on them) and buildings under it (their roofs, no
        /// pier on them). Crossings at the road's own ends are junctions, not obstacles.
        /// Where the road is in a tunnel (<paramref name="inTunnel"/>, per profile point;
        /// null for none) what stands on the ground over it is not in its way (issue #1001):
        /// a tunnel passes deep under a building or a landmark's pier. With a list in <paramref name="near"/> the roads
        /// that run along or slant under it count too, and are given there (<see cref="AddRoadsBelow"/>).
        /// </summary>
        static List<BridgeObstacle> Obstacles(EntityManager em, in Bezier3 curve, BridgePath path, float halfWidth, Entity self, bool[] inTunnel = null, List<RoadNear> near = null)
        {
            var obstacles = new List<BridgeObstacle>();
            if (path.Length <= 0f)
            {
                return obstacles;
            }

            AddRoadsBelow(em, curve, path, halfWidth, self, inTunnel, near != null, obstacles, near);
            AddRoadsToCome(curve, path, obstacles);   // the import's streets still to come under it (#1246)

            AddOthersUnder(em, path, inTunnel, curve.BoundsXZ(), halfWidth, obstacles);
            return obstacles;
        }

        /// <summary>What a deck passes over besides water, roads and tracks: buildings, works, other lines and landmarks.</summary>
        static void AddOthersUnder(EntityManager em, BridgePath path, bool[] inTunnel, float4 bounds, float halfWidth, List<BridgeObstacle> obstacles)
        {
            // Buildings under it.
            float reach = math.max(1f, halfWidth - 0.5f); // Under the deck, not merely beside it.
            using (var query = em.CreateEntityQuery(typeof(Building)))
            using (NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in buildings)
                {
                    AddUnder(path, inTunnel, bounds, reach, b.Footprint, b.GroundLevel + b.Height, obstacles);
                }
            }

            // Public services, car parks, depots and stations, and utility works under it (issue #35): their roofs too.
            float GroundUnder(float2 p) => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.y) : 0f;
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Current;
            using (var query = em.CreateEntityQuery(typeof(Services.ServiceBuilding)))
            using (NativeArray<Services.ServiceBuilding> services = query.ToComponentDataArray<Services.ServiceBuilding>(Allocator.Temp))
            {
                foreach (Services.ServiceBuilding b in services)
                {
                    Core.Assets.AssetDefinition d = catalog?.Find(b.AssetKey)?.Definition;
                    bool sized = d != null && d.WidthMetres > 0 && d.DepthMetres > 0;
                    float2 size = sized ? new float2((float)d.WidthMetres, (float)d.DepthMetres) : new float2(20f);
                    float height = sized ? (float)math.max(3.0, d.HeightMetres) : 8f;
                    float yaw = math.radians(b.Yaw);
                    var f = new Rect2(b.Position, new float2(math.sin(yaw), math.cos(yaw)), size * 0.5f);
                    AddUnder(path, inTunnel, bounds, reach, f, GroundUnder(b.Position) + height, obstacles);
                }
            }

            foreach ((Entity _, Transport.TransportFacility t) in Transport.TransportEditor.Facilities(em))
            {
                Core.Transport.TransportFacilityType type = Core.Transport.TransportCatalog.Type(t.Type.ToString());
                if (type == null || type.IsUndergroundStation || type.Kind == Core.Transport.TransportFacilityKind.BusStop && !type.OffStreet)
                {
                    continue; // Below the street, or a stop at the kerb of a road the bridge already clears.
                }

                AddUnder(path, inTunnel, bounds, reach, t.Footprint(type), GroundUnder(t.Position.xz) + Transport.TransportEditor.StandingHeight(type, t.Levels), obstacles);
            }

            using (var query = em.CreateEntityQuery(typeof(Core.Utilities.UtilityFacility)))
            using (NativeArray<Core.Utilities.UtilityFacility> works = query.ToComponentDataArray<Core.Utilities.UtilityFacility>(Allocator.Temp))
            {
                foreach (Core.Utilities.UtilityFacility u in works)
                {
                    Core.Utilities.FacilityType type = Core.Utilities.UtilityCatalog.Facility(u.Type.ToString());
                    if (type == null || type.Size <= 0f)
                    {
                        continue;
                    }

                    var f = new Rect2(u.Position.xz, new float2(math.sin(u.Yaw), math.cos(u.Yaw)), new float2(type.Size) * 0.5f);
                    AddUnder(path, inTunnel, bounds, reach, f, GroundUnder(u.Position.xz) + Utilities.UtilityEditor.StandingHeight(type), obstacles);
                }
            }

            AddAirports(em, path, inTunnel, bounds, reach, obstacles);   // #1703
            AddOtherLines(em, path, inTunnel, bounds, reach, obstacles); // monorails, funiculars, cable cars (#1765)

            // Landmark structures that declare their parts ([clearance], issue #571): a new bridge keeps clear of
            // their towers and piers, and over their deck where it passes above it. One passing under their deck is
            // not held here (its clearance under a landmark deck is not checked yet; see docs/ROADS.md). A deck below
            // a tower's or pier's top runs into it, and is told so (ObstacleKind.Support, #1001); a tunnel deep under
            // one is clear of it, as of a building.
            var solids = new List<Core.Assets.ClearanceSolid>();
            var pieces = new List<Core.Assets.ClearanceDeckPiece>();
            float4 around = Padded(bounds, halfWidth);
            foreach ((Core.Assets.ClearanceSolid solid, Core.Assets.ClearanceDeckPiece piece, bool isSolid) in OverheadStructures.LandmarkParts(em, around, solids, pieces))
            {
                if (isSolid)
                {
                    var f = new Rect2(new float2(solid.X, solid.Z), new float2(solid.AxisX, solid.AxisZ), new float2(solid.HalfAcross, solid.HalfAlong));
                    // A city import's road mapped there passes between the real piers (#1212): no pier of its own on the
                    // solid, and no clearance over its top asked (RoadNetworkEditor.ImportLandmarks.cs).
                    AddUnder(path, inTunnel, bounds, reach, f, ImportsAsMapped ? float.MinValue : solid.Top, obstacles, ObstacleKind.Support);
                    continue;
                }

                float2 a = new float2(piece.X0, piece.Z0), b = new float2(piece.X1, piece.Z1);
                float2 axis = math.normalizesafe(b - a, new float2(0f, 1f));
                var deck = new Rect2((a + b) * 0.5f, axis, new float2(piece.HalfWidth, math.distance(a, b) * 0.5f));
                if (Above(path, deck, reach, piece.Underside))
                {
                    AddUnder(path, inTunnel, bounds, reach, deck, piece.Top, obstacles);
                }
            }
        }

        /// <summary>
        /// The roads the city import builds later under the road being built (issue #1246): a short
        /// straight stretch of each through its crossing, on the map's XZ, and its half width. Null
        /// outside <see cref="WithRoadsToCome{T}"/>.
        /// </summary>
        static IReadOnlyList<(float2 a, float2 d, float halfWidth)> s_RoadsToCome;

        /// <summary>
        /// Builds with the roads still to come under it known (issue #1246): the bridges designed
        /// inside keep their piers off them, as off a road already built there, so those roads are not
        /// refused for a pier when they come. They ask no clearance of the deck: the import planned its
        /// heights (<c>ImportHeights</c>), and the road under keeps the editor's own crossing checks.
        /// </summary>
        public static T WithRoadsToCome<T>(IReadOnlyList<(float2 a, float2 d, float halfWidth)> roads, System.Func<T> build)
        {
            IReadOnlyList<(float2 a, float2 d, float halfWidth)> was = s_RoadsToCome;
            s_RoadsToCome = roads != null && roads.Count > 0 ? roads : null;
            try
            {
                return build();
            }
            finally
            {
                s_RoadsToCome = was;
            }
        }

        /// <summary>
        /// A stretch no pier may stand on wherever a road still to come (<see cref="s_RoadsToCome"/>)
        /// crosses under the road: its width across the deck at the crossing's angle, with the room
        /// <see cref="PierInTheWay"/> asks besides the pier margin. Crossings at the road's own ends are junctions.
        /// </summary>
        static void AddRoadsToCome(in Bezier3 curve, BridgePath path, List<BridgeObstacle> obstacles)
        {
            if (s_RoadsToCome == null) return;
            float length = path.Length;
            var found = new List<RoadGeometry.Crossing>();
            foreach ((float2 a, float2 d, float halfWidth) road in s_RoadsToCome)
            {
                var line = Bezier3.Line(new float3(road.a.x, 0f, road.a.y), new float3(road.d.x, 0f, road.d.y));
                found.Clear();
                RoadGeometry.FindCrossings(curve, length, line, math.distance(road.a, road.d), found);
                foreach (RoadGeometry.Crossing c in found)
                {
                    float along = path.AlongAt(c.TA);
                    if (along < RoadSpec.SnapRadius || length - along < RoadSpec.SnapRadius)
                    {
                        continue;
                    }

                    // The metre PierInTheWay asks, and one for the curve the road is built on, fitted to the OSM line.
                    float half = KeptBridges.HalfAlong(road.halfWidth + 2f, Sine(path.DirectionAt(along), line.Direction(c.TB)));
                    obstacles.Add(new BridgeObstacle(ObstacleKind.Road, along - half, along + half, float.MinValue, noPiers: true));
                }
            }
        }

        /// <summary>
        /// Adds a building-like obstacle for each stretch of the road's centre
        /// line over a footprint whose roof is at <paramref name="roof"/>: the
        /// deck keeps the building clearance over it and stands no pier on it.
        /// Points in a tunnel (<paramref name="inTunnel"/>, null for none) pass
        /// under it: it stands on the ground, above the tunnel's cover (#1001).
        /// </summary>
        static void AddUnder(BridgePath path, bool[] inTunnel, float4 bounds, float reach, in Rect2 f, float roof, List<BridgeObstacle> obstacles,
            ObstacleKind kind = ObstacleKind.Building)
        {
            float radius = math.length(f.HalfSize) + reach;
            if (s_Footprints != null && Holds(bounds, f.Centre, radius + BridgeRules.Current.PortalClear)) s_Footprints.Add(f);
            if (f.Centre.x + radius < bounds.x || f.Centre.x - radius > bounds.z || f.Centre.y + radius < bounds.y || f.Centre.y - radius > bounds.w)
            {
                return;
            }

            int first = -1;
            for (int k = 0; k <= path.Points.Length; k++)
            {
                bool inside = k < path.Points.Length && Under(f, path.Points[k].xz, reach) && !InTunnel(inTunnel, k);
                if (inside && first < 0)
                {
                    first = k;
                }
                else if (!inside && first >= 0)
                {
                    float from = path.Along[math.max(0, first - 1)], to = path.Along[math.min(path.Points.Length - 1, k)];
                    obstacles.Add(new BridgeObstacle(kind, (path.Along[first] + from) * 0.5f, (path.Along[k - 1] + to) * 0.5f,
                        roof + BridgeRules.Current.BuildingClearance, noPiers: true));
                    first = -1;
                }
            }
        }

        /// <summary>Whether profile point <paramref name="k"/> is in a tunnel.</summary>
        static bool InTunnel(bool[] inTunnel, int k) => inTunnel != null && k < inTunnel.Length && inTunnel[k];

        /// <summary>Whether the road crosses a footprint anywhere at or above <paramref name="height"/> (over a landmark's deck, not under it).</summary>
        static bool Above(BridgePath path, in Rect2 footprint, float reach, float height)
        {
            foreach (float3 p in path.Points)
            {
                if (p.y >= height && Under(footprint, p.xz, reach)) return true;
            }

            return false;
        }

        /// <summary>Whether a point of the road's centre line is within <paramref name="reach"/> of a footprint.</summary>
        static bool Under(in Rect2 footprint, float2 p, float reach)
        {
            float2 d = p - footprint.Centre;
            float across = math.abs(math.dot(d, footprint.Right)), along = math.abs(math.dot(d, footprint.Forward));
            return across <= footprint.HalfSize.x + reach && along <= footprint.HalfSize.y + reach;
        }

        /// <summary>The sine of the angle two roads cross at.</summary>
        static float Sine(float3 a, float3 b) => math.abs(math.cross(a, b).y);

        /// <summary>
        /// The clear height a built road or railway needs under a new bridge over it (<see cref="SectionClearance"/>).
        /// A city import's bridges ask the road class's alone: their heights are planned before what is below is known.
        /// </summary>
        static float ClearanceUnderNew(EntityManager em, Entity segment, CrossSection section) =>
            !ImportsAsMapped ? SectionClearance.Over(section)
            : RoadEngineering.MinClearance(em.HasComponent<RoadCrossSectionInfo>(segment) ? em.GetComponentData<RoadCrossSectionInfo>(segment).Class : RoadClass.Local);

        /// <summary>
        /// The room left over a road <paramref name="section"/> wide passing at height <paramref name="mine"/> under a
        /// built bridge at <paramref name="t"/>, metres: from the lowest point of the deck, girder or arch over any part of the
        /// road's width down to the clearance the road needs; negative when it is short.
        /// </summary>
        static float RoomUnder(EntityManager em, Entity bridge, in RoadSegment data, float t, float mine, CrossSection section, float3 along)
        {
            float sine = math.lengthsq(along) > 0f ? Sine(math.normalizesafe(new float3(along.x, 0f, along.z)), data.Curve.Direction(t)) : 1f;
            return KeptBridges.LowestUnderside(em, bridge, data, t, KeptBridges.HalfAlong(section.HalfWidth, sine)) - mine - SectionClearance.Over(section);
        }

        // ------------------------------------------------------------------ built segments

        /// <summary>
        /// Designs the bridges of a newly built elevated segment, keeps its spans
        /// on it, and returns which profile points are on structures and the price.
        /// </summary>
        static bool[] BuildBridges(EntityManager em, Entity segment, TerrainMap map, float3[] profile, float halfWidth, in BridgeWish wish,
            TerraformContext context, out RoadGrading.StructureResult price, bool[] inTunnel = null)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            BridgeDesign design = DesignBridges(em, map, data.Curve, profile, halfWidth, wish, segment, out BridgePath path, inTunnel, EndsOf(em, segment));
            StoreBridges(em, segment, path, design);
            price = Priced(design, context);
            return Flags(path, design);
        }

        /// <summary>
        /// Prices <paramref name="extraWidth"/> metres more deck on a segment's
        /// existing spans (a road widened in place), each at its design's price for what the road
        /// then carries (<paramref name="loads"/>), and returns its structure flags.
        /// </summary>
        static bool[] WidenBridges(EntityManager em, Entity segment, TerrainMap map, float3[] profile, float extraWidth, BridgeLoads loads,
            TerraformContext context, out RoadGrading.StructureResult price)
        {
            var path = new BridgePath(profile);
            BridgeStation[] stations = path.Stations(map);
            price = default;
            var flags = new bool[profile.Length];
            if (!em.HasBuffer<RoadBridgeSpan>(segment))
            {
                return flags;
            }

            DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            BridgeRules rules = BridgeRules.Current;
            if (extraWidth > 0.01f) price.Bridges = WideningQuantities(ReadBridgeSpans(em, segment), path, stations, extraWidth, 2f * KeptBridges.DeckHalf(em, segment, SegmentCrossSection.HalfWidth(em, segment))); // #1765
            for (int i = 0; i < spans.Length; i++)
            {
                float a = path.AlongAt(spans[i].T0), b = path.AlongAt(spans[i].T1);
                price.Length += b - a;
                if (context == TerraformContext.Game)
                {
                    price.Cost += rules.SpanCost(spans[i].Type, b - a, extraWidth, BridgeDesigner.MeanHeight(stations, a, b), spans[i].Form, loads) * BridgeUpkeep.Current.WideningPermille / 1000.0;
                }

                for (int k = 0; k < flags.Length; k++)
                {
                    flags[k] |= path.Along[k] >= a - 1e-3f && path.Along[k] <= b + 1e-3f;
                }
            }

            return flags;
        }

        /// <summary>The spans of a design, structure by structure.</summary>
        static IEnumerable<BridgeSpan> SpansOf(BridgeDesign design)
        {
            foreach (BridgeStructure structure in design.Structures)
            {
                foreach (BridgeSpan span in structure.Spans) yield return span;
            }
        }

        /// <summary>A segment's kept spans in metres along a <paramref name="profile"/> of its curve.</summary>
        static List<BridgeSpan> SpansOf(EntityManager em, Entity segment, float3[] profile)
        {
            var list = new List<BridgeSpan>();
            var path = new BridgePath(profile);
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            for (int i = 0; spans.IsCreated && i < spans.Length; i++) list.Add(spans[i].Along(path.AlongAt(spans[i].T0), path.AlongAt(spans[i].T1)));
            return list;
        }

        static void StoreBridges(EntityManager em, Entity segment, BridgePath path, BridgeDesign design)
        {
            DynamicBuffer<RoadBridgeSpan> buffer = em.HasBuffer<RoadBridgeSpan>(segment)
                ? em.GetBuffer<RoadBridgeSpan>(segment)
                : em.AddBuffer<RoadBridgeSpan>(segment);
            buffer.Clear();
            foreach (BridgeStructure structure in design.Structures)
            {
                foreach (BridgeSpan span in structure.Spans)
                {
                    buffer.Add(new RoadBridgeSpan(path.TAt(span.From), path.TAt(span.To), span));
                }
            }

            KeepPiers(em, segment, path, design);
        }

        /// <summary>Keeps the piers placed for what is below them (#1765); a segment without any has no buffer.</summary>
        static void KeepPiers(EntityManager em, Entity segment, BridgePath path, BridgeDesign design)
        {
            var piers = new List<RoadBridgePier>();
            foreach (BridgeStructure structure in design.Structures)
            {
                foreach (PlacedPier p in structure.Placed) piers.Add(new RoadBridgePier { T = path.TAt(p.Along), Form = p.Form, Left = p.Left, Right = p.Right });
            }

            if (piers.Count == 0)
            {
                if (em.HasBuffer<RoadBridgePier>(segment)) em.RemoveComponent<RoadBridgePier>(segment);
                return;
            }

            CopyPiers(em, piers, 0f, 1f, segment);
        }

        /// <summary>A segment's placed piers, or null when it has none.</summary>
        static List<RoadBridgePier> ReadBridgePiers(EntityManager em, Entity segment)
        {
            DynamicBuffer<RoadBridgePier> piers = KeptBridges.PiersOf(em, segment);
            if (!piers.IsCreated || piers.Length == 0) return null;
            var list = new List<RoadBridgePier>(piers.Length);
            foreach (RoadBridgePier p in piers) list.Add(p);
            return list;
        }

        /// <summary>Gives the piece of a cut road between t0 and t1 the placed piers that stand on it, one at the cut to both pieces.</summary>
        static void CopyPiers(EntityManager em, List<RoadBridgePier> piers, float t0, float t1, Entity piece)
        {
            if (piers == null) return;
            DynamicBuffer<RoadBridgePier> kept = em.HasBuffer<RoadBridgePier>(piece) ? em.GetBuffer<RoadBridgePier>(piece) : em.AddBuffer<RoadBridgePier>(piece);
            kept.Clear();
            foreach (RoadBridgePier p in piers)
            {
                if (p.T < t0 - KeptBridges.Tolerance || p.T > t1 + KeptBridges.Tolerance) continue;
                RoadBridgePier part = p;
                part.T = math.saturate((p.T - t0) / (t1 - t0));
                kept.Add(part);
            }
        }

        /// <summary>How a segment's deck hangs below its curve between the supports of a stress ribbon bridge (#1765); null for every other road. Only spans kept with the road.</summary>
        public static HungDeck HungDeckOf(EntityManager em, Entity segment)
        {
            if (!em.HasBuffer<RoadBridgeSpan>(segment)) return null;
            DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            bool ribbon = false;
            for (int i = 0; i < spans.Length; i++) ribbon |= spans[i].Form == BridgeForm.StressRibbon;
            if (!ribbon) return null;
            var path = new BridgePath(RoadGrading.CurveProfile(em.GetComponentData<RoadSegment>(segment).Curve));
            var along = new List<BridgeSpan>(spans.Length);
            for (int i = 0; i < spans.Length; i++) along.Add(spans[i].Along(path.AlongAt(spans[i].T0), path.AlongAt(spans[i].T1)));
            return path.HungBy(along, BridgeRules.Current);
        }

        /// <summary>A segment's kept bridge spans, or null when it has none.</summary>
        static List<RoadBridgeSpan> ReadBridgeSpans(EntityManager em, Entity segment)
        {
            if (!em.HasBuffer<RoadBridgeSpan>(segment))
            {
                return null;
            }

            var spans = new List<RoadBridgeSpan>();
            DynamicBuffer<RoadBridgeSpan> source = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            for (int i = 0; i < source.Length; i++) spans.Add(source[i]);
            return spans;
        }

        /// <summary>Gives the two pieces of a segment split at <paramref name="t"/> the parts of its bridges that fall on them.</summary>
        static void SplitBridges(EntityManager em, List<RoadBridgeSpan> spans, float t, Entity left, Entity right)
        {
            if (spans == null)
            {
                return;
            }

            DynamicBuffer<RoadBridgeSpan> l = em.AddBuffer<RoadBridgeSpan>(left);
            foreach (RoadBridgeSpan s in spans)
            {
                if (s.T0 < t - 1e-5f)
                {
                    l.Add(s.Over(s.T0 / t, math.min(s.T1, t) / t));
                }
            }

            DynamicBuffer<RoadBridgeSpan> r = em.AddBuffer<RoadBridgeSpan>(right);
            foreach (RoadBridgeSpan s in spans)
            {
                if (s.T1 > t + 1e-5f)
                {
                    r.Add(s.Over((math.max(s.T0, t) - t) / (1f - t), (s.T1 - t) / (1f - t)));
                }
            }
        }

        /// <summary>
        /// Whether a new road passing under an existing bridge where they cross
        /// would run into one of its piers. Roads passing over it never do, and
        /// a tunnel runs into the pier's foundation instead, or passes below it (#1686).
        /// </summary>
        static bool PierBlocks(EntityManager em, Entity segment, float tOnSegment, float tOnRoad, float3 point,
            float startHeight, float endHeight, RoadVerticalMode mode, CrossSection section, in Core.Underground.TunnelWish wish, float3 along)
        {
            RoadSegment existing = em.GetComponentData<RoadSegment>(segment);
            float ground = MapSession.HasMap ? MapSession.Current.HeightAt(point.xz) : 0f;
            float mine = mode == RoadVerticalMode.FollowTerrain ? ground : math.lerp(startHeight, endHeight, tOnRoad);
            if (mode.Tunnels() && ground - mine >= UndergroundTunnels.TunnelFrom(section, wish.Form, UndergroundTunnels.OverheadOf(section, wish))) return false;   // in a tunnel as the plan has it (#1757)
            return existing.Curve.Position(tOnSegment).y > mine
                && PierInTheWay(em, segment, tOnSegment, section.HalfWidth, Sine(existing.Curve.Direction(tOnSegment), along));
        }

        /// <summary>
        /// How much lower a new road passing under an existing bridge where they
        /// cross would have to go to keep the clearance it needs under the deck,
        /// metres (issue #35); 0 when it does not pass under one.
        /// </summary>
        static float UnderDeckShort(EntityManager em, Entity segment, float tOnSegment, float tOnRoad, float3 point,
            float startHeight, float endHeight, CrossSection section, RoadVerticalMode mode, float3 along)
        {
            RoadSegment existing = em.GetComponentData<RoadSegment>(segment);
            float ground = MapSession.HasMap ? MapSession.Current.HeightAt(point.xz) : 0f;
            float mine = mode == RoadVerticalMode.FollowTerrain ? ground : math.lerp(startHeight, endHeight, tOnRoad);
            float over = mine - existing.Curve.Position(tOnSegment).y;
            if (over >= 0f || !KeptBridges.OnStructure(em, segment, existing, tOnSegment, ground))
            {
                return 0f;
            }

            return math.max(0f, -RoomUnder(em, segment, existing, tOnSegment, mine, section, along));
        }

        /// <summary>Whether one of a segment's spans is the short one over a trestle's tower (<see cref="BridgeRules.IsTowerSpan"/>), and stands on one.</summary>
        internal static bool IsTowerSpan(DynamicBuffer<RoadBridgeSpan> spans, int i, float length)
        {
            if (spans[i].Form != BridgeForm.SteelTrestle || (spans[i].Pier != BridgePierForm.Auto && spans[i].Pier != BridgePierForm.SteelTower) || i == 0 || i == spans.Length - 1) return false;
            var three = new BridgeSpan[3];
            for (int k = 0; k < 3; k++) three[k] = spans[i - 1 + k].Along(spans[i - 1 + k].T0 * length, spans[i - 1 + k].T1 * length);
            return BridgeRules.IsTowerSpan(three, 1);
        }

        /// <summary>
        /// Whether a pier of an existing bridge stands where a road
        /// <paramref name="halfWidth"/> metres wide each side would pass under it, over its whole width: a road that crosses
        /// at a slant (<paramref name="sine"/> of the angle) lies under more of the bridge.
        /// </summary>
        static bool PierInTheWay(EntityManager em, Entity segment, float tOnSegment, float halfWidth, float sine)
        {
            if (!em.HasBuffer<RoadBridgeSpan>(segment))
            {
                return false;
            }

            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            DynamicBuffer<RoadBridgePier> placed = KeptBridges.PiersOf(em, segment);
            float room = KeptBridges.HalfAlong(halfWidth + 1f, sine) + BridgeRules.Current.PierMargin;
            for (int i = 1; i < spans.Length; i++)
            {
                // A trestle's tower stands under the whole of its short span (#1765).
                if (tOnSegment > spans[i].T0 && tOnSegment < spans[i].T1 && IsTowerSpan(spans, i, data.Length))
                {
                    return true;
                }

                if (math.abs(spans[i].T0 - spans[i - 1].T1) > 1e-4f)
                {
                    continue; // An abutment: the end of one bridge, the start of the next.
                }

                if (KeptBridges.TryPier(placed, spans[i].T0, out _)) continue; // its legs are looked at as they stand (CheckUnderBridges)
                if (math.abs(spans[i].T0 - tOnSegment) * data.Length < room)
                {
                    return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ reading

        /// <summary>
        /// A segment's bridge spans: the ones kept on it, or (for roads saved
        /// before bridges were kept) designed afresh. Empty for roads on the ground.
        /// </summary>
        public static List<RoadBridgeSpan> BridgeSpans(EntityManager em, Entity segment)
        {
            var list = new List<RoadBridgeSpan>();
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            if (!Bridged(data.Vertical))
            {
                return list;
            }

            if (em.HasBuffer<RoadBridgeSpan>(segment))
            {
                DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
                for (int i = 0; i < spans.Length; i++) list.Add(spans[i]);
                return list;
            }

            if (!MapSession.HasMap)
            {
                return list;
            }

            float3[] profile = RoadGrading.CurveProfile(data.Curve);
            bool[] inTunnel = data.Vertical.Tunnels() ? UndergroundTunnels.InTunnel(em, segment, MapSession.Current, profile) : null;
            BridgeDesign design = DesignBridges(em, MapSession.Current, data.Curve, profile, SegmentCrossSection.HalfWidth(em, segment),
                new BridgeWish { AsBefore = true }, segment, out BridgePath path, inTunnel);
            foreach (BridgeStructure structure in design.Structures)
            {
                foreach (BridgeSpan span in structure.Spans)
                {
                    list.Add(new RoadBridgeSpan(path.TAt(span.From), path.TAt(span.To), span));
                }
            }

            return list;
        }
    }
}
