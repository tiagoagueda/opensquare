using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    public static partial class RoadNetworkEditor
    {
        /// <summary>A click this close to a junction turns that junction into the roundabout.</summary>
        public const float RoundaboutJunctionSnap = 12f;

        /// <summary>
        /// Half the width of the widest road the roundabout search through the spatial index
        /// allows for (issue #566), metres: a road is near the ring when its bounds come within
        /// the ring's outer radius plus its half-width; this is more than any road's.
        /// </summary>
        const float RoundaboutSearchHalfWidth = 60f;

        /// <summary>A road that comes within the ring is cut where its centre line meets the ring's centre line.</summary>
        sealed class RoundaboutCut
        {
            public Entity Segment;
            public RoadSegment Data;
            public CrossSection Section;

            /// <summary>Curve parameters where the centre line crosses the ring, in order.</summary>
            public readonly List<float> Crossings = new List<float>();

            /// <summary>Whether the curve's start is inside the ring.</summary>
            public bool StartInside;

            /// <summary>Index into the plan's arms of each crossing.</summary>
            public readonly List<int> Arms = new List<int>();

            // A ring redesigned in place (#737, RoadNetworkEditor.Redesign.cs).

            /// <summary>Whether the road's start and end stood on the old ring.</summary>
            public bool StartOnRing, EndOnRing;

            /// <summary><see cref="Data"/>'s curve is the road's carried on to a smaller ring, or drawn anew to it.</summary>
            public bool Extended, Bent;

            /// <summary>The road's own parameters at the curve's ends (0 and 1 unless carried on), and the curve's where the road began and ended.</summary>
            public float From, To = 1f, OldFrom, OldTo = 1f;

            /// <summary>The road's own parameter at one of the curve's.</summary>
            public float Own(float t) => math.lerp(From, To, t);
        }

        /// <summary>
        /// Works out what <see cref="BuildRoundabout"/> would do at p, changing nothing.
        /// The centre snaps to a junction within <see cref="RoundaboutJunctionSnap"/>, or
        /// to the nearest point of a road within <see cref="RoadSpec.SnapRadius"/>. Inside
        /// a ring the game built, it is that ring redesigned, about its own centre (issue #737).
        /// </summary>
        public static RoundaboutPlan PlanRoundabout(EntityManager em, float3 p, RoundaboutSize size) =>
            AnalyseRoundabout(em, p, size, 0f, out _);

        /// <summary>
        /// As <see cref="PlanRoundabout(EntityManager, float3, RoundaboutSize)"/>, below ground (#1679): <paramref name="depth"/>
        /// metres under the surface, on a tunnel at about that depth or anew. 0: where the road or junction there lies.
        /// </summary>
        public static RoundaboutPlan PlanRoundabout(EntityManager em, float3 p, RoundaboutSize size, float depth) =>
            AnalyseRoundabout(em, p, size, depth, out _);

        static RoundaboutPlan AnalyseRoundabout(EntityManager em, float3 p, RoundaboutSize size, float depth, out List<RoundaboutCut> cuts)
        {
            RoundaboutSpec spec = RoundaboutDesign.Spec(size);
            var plan = new RoundaboutPlan { Size = size, Spec = spec };
            cuts = new List<RoundaboutCut>();

            StandingRing old = RingAt(em, p); // redesigned in place (#737)
            if (old != null && depth > 0f && !RingBelow(em, old)) old = null; // a new one under it (#1679)
            Entity junction = old != null ? Entity.Null : FindNode(em, p, RoundaboutJunctionSnap);
            if (old == null && depth > 0f)
            {
                PlaceBelow(em, plan, p, depth); // #1679
            }
            else if (old != null)
            {
                plan.Replaces = old;
                plan.Centre = OnGround(old.Whole ? old.Centre : p);
                if (RingBelow(em, old))
                {
                    plan.Below = true;
                    plan.Centre.y = RingLevel(em, old);
                }

                if (!old.Whole || (old.Closed && old.Size == size))
                {
                    plan.Issue = old.Whole ? RoundaboutPlan.Problem.SameDesign : RoundaboutPlan.Problem.BrokenRing;
                    return plan;
                }
            }
            else if (junction != Entity.Null)
            {
                plan.Junction = junction;
                plan.Centre = Position(em, junction);
                plan.Below = JunctionInTunnel(em, junction);
            }
            else
            {
                Entity road = FindSegment(em, p, RoadSpec.SnapRadius, out float t);
                if (road != Entity.Null)
                {
                    plan.Road = road;
                    plan.Centre = em.GetComponentData<RoadSegment>(road).Curve.Position(t);
                    plan.Below = InTunnelAt(em, road, t);
                }
                else
                {
                    plan.Centre = OnGround(p);
                }
            }

            float3 c = plan.Centre;
            float rc = spec.CentreRadius;
            float outer = spec.OuterRadius;
            if (MapSession.HasMap && !plan.Below) plan.Hills = HillsNear(em, new float4(c.xz - outer, c.xz + outer));

            // The ring must be on the map and out of the water: check its outer edge.
            for (int q = 0; q < 4; q++)
            {
                Bezier3 arc = RoundaboutDesign.Arc(new float3(c.x, 0f, c.z), outer, q * math.PI * 0.5f, (q + 1) * math.PI * 0.5f);
                if (!InsideMap(arc))
                {
                    plan.Issue = RoundaboutPlan.Problem.OutsideMap;
                    return plan;
                }

                if (!plan.Below && !IsBuildable(arc))
                {
                    plan.Issue = RoundaboutPlan.Problem.Water;
                    return plan;
                }
            }

            // A side road at a junction just outside the ring is also too close to it. The
            // junction is the thing to tell the player about, so that check goes first.
            bool roadTooClose = false;

            // The roads near the ring: under the spatial index (issue #566) only those whose bounds come within reach of it,
            // else every road; each tested below exactly as the scan tests it, and the cuts sorted by entity index after.
            var candidates = new List<(Entity entity, RoadSegment data)>();
            if (Indexed(em))
            {
                float pad = outer + RoundaboutSearchHalfWidth + 1f + IndexPad;
                var near = new List<int>();
                s_SegmentGrid.Query(c.x - pad, c.z - pad, c.x + pad, c.z + pad, near);
                foreach (int key in near)
                {
                    Entity e = s_SegmentOf[key];
                    if (em.Exists(e) && em.HasComponent<RoadSegment>(e)) candidates.Add((e, em.GetComponentData<RoadSegment>(e)));
                }
            }
            else
            {
                using var query = em.CreateEntityQuery(typeof(RoadSegment));
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
                for (int i = 0; i < segments.Length; i++) candidates.Add((entities[i], segments[i]));
            }

            // In persistent-id order either way, so the first problem found is the same on every machine (#1017).
            candidates.Sort((x, y) => CompareOrder(em, x.entity, y.entity));
            foreach ((Entity entity, RoadSegment standing) in candidates)
            {
                if (old != null && old.Segments.Contains(entity)) continue;
                var cut = new RoundaboutCut { Segment = entity, Data = standing };
                if (old != null && (old.Nodes.Contains(standing.Start) || old.Nodes.Contains(standing.End)))
                {
                    plan.Issue = CarryOnToRing(em, old, rc, cut);
                    if (!plan.Valid) return plan;
                }

                RoadSegment data = cut.Data;
                float half = SegmentCrossSection.HalfWidth(em, entity);
                if (plan.Below)
                {
                    // Only the tunnels at its own level join a ring below ground; what runs over or under it stays (#1679).
                    RingLevelKind level = LevelOf(em, entity, data, c, outer + half + 1f, cut);
                    if (level == RingLevelKind.Apart) continue;
                    if (level == RingLevelKind.InTheWay)
                    {
                        plan.Issue = RoundaboutPlan.Problem.OnStructure;
                        return plan;
                    }
                }

                float reach = outer + half + 1f;
                float4 bounds = data.Curve.BoundsXZ();
                if (c.x < bounds.x - reach || c.x > bounds.z + reach || c.z < bounds.y - reach || c.z > bounds.w + reach)
                {
                    continue;
                }

                // Sample the centre line's distance from the ring's centre line, then find the crossings exactly.
                int steps = math.clamp((int)math.ceil(data.Length / 0.5f), 16, 2048);
                float previous = Radial(data.Curve, 0f, c, rc);
                float nearest = previous;
                cut.StartInside = previous < 0f;
                for (int k = 1; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    float f = Radial(data.Curve, t, c, rc);
                    nearest = math.min(nearest, f);
                    if ((previous < 0f) != (f < 0f))
                    {
                        cut.Crossings.Add(Bisect(data.Curve, (k - 1) / (float)steps, t, c, rc));
                    }

                    if (f < 0f && !plan.Below && data.Vertical.Elevates() && MapSession.HasMap && cut.Own(t) >= 0f && cut.Own(t) <= 1f)
                    {
                        // The ring is on the ground: it can't cut a road on a bridge over it or in a tunnel under it.
                        float ground = MapSession.Current.HeightAt(data.Curve.Position(t).xz);
                        if (KeptBridges.OnStructure(em, entity, data, t, ground) || data.InTunnelAt(t, ground, UndergroundTunnels.TunnelFrom(em, entity)))
                        {
                            plan.Issue = RoundaboutPlan.Problem.OnStructure;
                            return plan;
                        }
                    }

                    previous = f;
                }

                if (nearest >= 0f)
                {
                    // Never reaches the ring's centre line: it must stay clear of the ring altogether.
                    if (nearest + rc < outer + half)
                    {
                        roadTooClose = true;
                    }

                    continue;
                }

                cut.Section = SegmentCrossSection.Read(em, entity);
                if (cut.Section.Has(LaneType.LightRail))
                {
                    plan.Issue = RoundaboutPlan.Problem.TramTrack;
                    return plan;
                }

                cuts.Add(cut);
            }

            // Deterministic order whatever the query returned: persistent ids, as the arms' splits take new ids in this order (#1017).
            cuts.Sort((a, b) => CompareOrder(em, a.Segment, b.Segment));

            var halfWidths = new List<float>();
            foreach (RoundaboutCut cut in cuts)
            {
                plan.RoadsTaken++;
                float half = cut.Section.HalfWidth;
                foreach (float t in cut.Crossings)
                {
                    cut.Arms.Add(plan.ArmAngles.Count);
                    plan.ArmAngles.Add(RoundaboutDesign.AngleOf(c, cut.Data.Curve.Position(t)));
                    halfWidths.Add(half);
                }

                // The pieces kept outside the ring must be long enough to be roads of their own.
                foreach ((float t0, float t1) in OutsidePieces(cut))
                {
                    if (cut.Data.Curve.Sub(t0, t1).Length() < RoadSpec.MinSegmentLength)
                    {
                        plan.Issue = RoundaboutPlan.Problem.JunctionTooClose;
                        return plan;
                    }
                }

                PlanExtensions(plan, cut); // #737
            }

            if (roadTooClose)
            {
                plan.Issue = RoundaboutPlan.Problem.RoadTooClose;
                return plan;
            }

            // Roads must meet the ring with room between their kerbs.
            int n = plan.ArmAngles.Count;
            if (n > 1)
            {
                var order = new List<int>();
                for (int a = 0; a < n; a++)
                {
                    order.Add(a);
                }

                order.Sort((x, y) => plan.ArmAngles[x].CompareTo(plan.ArmAngles[y]));
                for (int a = 0; a < n; a++)
                {
                    int i = order[a], j = order[(a + 1) % n];
                    float gap = plan.ArmAngles[j] - plan.ArmAngles[i];
                    if (gap <= 0f)
                    {
                        gap += 2f * math.PI;
                    }

                    if (gap * rc - halfWidths[i] - halfWidths[j] < RoundaboutDesign.MinGapBetweenArms)
                    {
                        plan.Issue = RoundaboutPlan.Problem.ArmsTooClose;
                        return plan;
                    }
                }
            }

            // The ring takes the class of the biggest road that joins it (but is never a motorway) and carries their utility lines.
            RoadClass ringClass = RoadClass.Local;
            var modules = new List<UndergroundModule>();
            var overhead = OverheadWires.None;
            foreach (RoundaboutCut cut in cuts)
            {
                plan.StateRoad |= RoadCosts.IsState(cut.Section);
                if (cut.Crossings.Count == 0)
                {
                    continue;
                }

                ringClass = Bigger(ringClass, cut.Section.Class);
                modules.AddRange(cut.Section.Modules);
                overhead |= cut.Section.Overhead & OverheadWires.Trolleybus;
            }

            if (old != null)
            {
                // What the old ring carried goes on round the new one (#737), and it comes down at a demolition's price.
                modules.AddRange(old.Section.Modules);
                overhead |= old.Section.Overhead & OverheadWires.Trolleybus;
                plan.StateRoad |= RoadCosts.IsState(old.Section);
                plan.OldRingCents = RingDemolitionCents(em, old);
            }

            CrossSection ring = RoundaboutDesign.RingSection(size, GameSetup.Current.TrafficSides.Road, ringClass, modules);
            if (plan.Below && !cuts.Exists(k => k.Section.Has(LaneType.Sidewalk))) WithoutPavement(ring); // #1679
            ring.Overhead = overhead; // trolleybuses follow the wire round the ring

            plan.Ring = ring = LaidForItsPlace(em, plan, ring); // the way round there (#1729, RoadNetworkEditor.RingSides.cs)
            plan.StateRoad |= RoadCosts.IsState(ring);
            foreach (RoundaboutCut cut in cuts)
            {
                // Another level's line under a road taken in must go on under the ring (issue #818); a road wholly inside carries nothing on.
                var lost = new CrossSection();
                foreach (UndergroundModule m in cut.Section.Modules)
                {
                    bool carried = false;
                    foreach (UndergroundModule r in ring.Modules)
                    {
                        carried |= cut.Crossings.Count > 0 && r.Kind == m.Kind && r.Rating == m.Rating;
                    }

                    if (!carried) lost.Modules.Add(m);
                }

                plan.StateLineRefusal ??= OpenSquare.Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(lost);

                // Track cut or taken in goes, and a drawn platform beside it would go with it (#1388): remove the platform first.
                if (plan.Valid && (Stations.PlatformGuard.RemovalRefusal(em, cut.Segment) ?? Freight.FreightGuard.RemovalRefusal(em, cut.Segment)) is string platform)
                {
                    plan.Issue = RoundaboutPlan.Problem.Platform;
                    plan.PlatformRefusal = platform;
                }
            }
            // Nor over a goods terminal, or too near its dangerous goods (#1363).
            if (plan.Valid && (Freight.FreightZones.RingRefusal(em, plan) ?? AirportRingRefusal(em, plan)) is string goods)   // nor over what an airport uses (#1703)
            {
                plan.Issue = RoundaboutPlan.Problem.Platform;
                plan.PlatformRefusal = goods;
            }

            float round = 2f * math.PI * rc;
            plan.Construction = RoadCosts.Build(ring, round);
            plan.UpkeepPerYearCents = RoadCosts.UpkeepPerYear(ring, round).Total;
            if (plan.Below && plan.Valid) PlanCavern(em, plan, cuts); // #1679
            return plan;
        }

        /// <summary>
        /// The earthworks of a valid plan's ring, priced in <paramref name="context"/>, worked
        /// out without grading anything (issue #886: the whole bill is checked before it is
        /// built): each piece of the ring between its nodes graded as <see cref="BuildRoundabout"/>
        /// grades it, on the ground as it is now. Kept in the plan's <see cref="RoundaboutPlan.Earthworks"/>.
        /// </summary>
        public static TerraformResult EstimateRoundaboutEarthworks(RoundaboutPlan plan, TerraformContext context)
        {
            var total = default(TerraformResult);
            if (plan == null)
            {
                return total;
            }

            if (plan.Valid && !plan.Below && plan.Ring != null && MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                bool anticlockwise = RoundaboutDesign.Anticlockwise(plan.Sides.Road);
                List<float> angles = RoundaboutDesign.RingNodeAngles(plan.ArmAngles, anticlockwise);
                float3 c = plan.Centre;
                float rc = plan.Spec.CentreRadius;
                var nodes = new float3[angles.Count];
                for (int i = 0; i < angles.Count; i++)
                {
                    nodes[i] = OnGround(RoundaboutDesign.OnCircle(c, rc, angles[i]));
                }

                for (int i = 0; i < angles.Count; i++)
                {
                    int j = (i + 1) % angles.Count;
                    float sweep = RoundaboutDesign.Sweep(angles[i], angles[j], anticlockwise);
                    var piece = new RoadSegment { Curve = RoundaboutDesign.Arc(c, rc, angles[i], angles[i] + sweep).WithEnds(nodes[i], nodes[j]) };
                    TerraformResult r = RoadGrading.Grade(map, piece, plan.Ring.HalfWidth, nodes[i].y, nodes[j].y, context, out _, apply: false, hills: plan.Hills);
                    total.Volume += r.Volume;
                    total.Cost += r.Cost;
                    total.Cut += r.Cut;
                    total.Fill += r.Fill;
                }

                foreach ((Bezier3 curve, float halfWidth) in plan.Extensions) GradeExtension(map, curve, halfWidth, context, ref total, apply: false);

                // The wood under the ring (issue #1823), as BuildRoundabout fells it.
                if (context == TerraformContext.Game) total.Cost += Zoning.WoodlandWorks.FeeCents(RingWood(plan, angles, anticlockwise)) / 100.0;
            }

            plan.Earthworks = total;
            return total;
        }

        /// <summary>The wood under a planned roundabout's ring and the roads carried on to it.</summary>
        static Core.Forestry.ForestStands.Felling RingWood(RoundaboutPlan plan, List<float> angles, bool anticlockwise)
        {
            var curves = new List<(Bezier3 curve, float halfWidth)>(plan.Extensions);
            for (int i = 0; i < angles.Count; i++)
            {
                float sweep = RoundaboutDesign.Sweep(angles[i], angles[(i + 1) % angles.Count], anticlockwise);
                curves.Add((RoundaboutDesign.Arc(plan.Centre, plan.Spec.CentreRadius, angles[i], angles[i] + sweep), plan.Ring.HalfWidth));
            }

            return Zoning.WoodlandWorks.OfCurves(curves);
        }

        /// <summary>
        /// Builds a roundabout at p: a ring of one-way road round a central island,
        /// real size (<see cref="RoundaboutDesign.Spec"/>). Placed on a junction it
        /// replaces the junction; on a road it splits the road; on open ground it
        /// stands alone until roads are drawn to it. Every road that reaches the ring
        /// is cut where it meets it and joins it there; road inside the ring goes.
        /// Placed inside a ring the game built, it takes that ring's place, about the same
        /// centre (issue #737): its roads are cut back to a bigger ring or carried on to a
        /// smaller one, and the ring keeps its name and the lines and wires it carried.
        /// Traffic circulates anticlockwise where it drives on the right. The ring is
        /// graded through layer 1 like any road. Returns false (changing nothing) if
        /// the plan is not valid.
        /// </summary>
        public static bool BuildRoundabout(EntityManager em, float3 p, RoundaboutSize size, TerraformContext context,
            out RoundaboutPlan plan, out TerraformResult grading) => BuildRoundabout(em, p, size, 0f, context, out plan, out grading);

        /// <summary>As above, below ground (#1679): see <see cref="PlanRoundabout(EntityManager, float3, RoundaboutSize, float)"/>.</summary>
        public static bool BuildRoundabout(EntityManager em, float3 p, RoundaboutSize size, float depth, TerraformContext context,
            out RoundaboutPlan plan, out TerraformResult grading)
        {
            grading = default;
            plan = AnalyseRoundabout(em, p, size, depth, out List<RoundaboutCut> cuts);
            if (!plan.Valid)
            {
                return false;
            }

            GetOrCreateNetwork(em);
            bool anticlockwise = RoundaboutDesign.Anticlockwise(plan.Sides.Road);
            RoundaboutSpec spec = plan.Spec;
            float3 c = plan.Centre;
            var touched = new HashSet<Entity>();

            CrossSection ring = plan.Ring;

            // One node per arm, plus bends so no ring segment is more than a quarter turn.
            List<float> angles = RoundaboutDesign.RingNodeAngles(plan.ArmAngles, anticlockwise);
            var ringNodes = new Entity[angles.Count];
            for (int i = 0; i < angles.Count; i++)
            {
                float3 on = RoundaboutDesign.OnCircle(c, spec.CentreRadius, angles[i]);
                on.y = c.y;
                ringNodes[i] = CreateNode(em, plan.Below ? on : OnGround(on));
                touched.Add(ringNodes[i]);
            }

            var armNode = new Entity[plan.ArmAngles.Count];
            for (int a = 0; a < armNode.Length; a++)
            {
                float best = float.MaxValue;
                for (int i = 0; i < angles.Count; i++)
                {
                    float d = math.abs(RoundaboutDesign.Sweep(angles[i], plan.ArmAngles[a], true));
                    d = math.min(d, 2f * math.PI - d);
                    if (d < best)
                    {
                        best = d;
                        armNode[a] = ringNodes[i];
                    }
                }
            }

            // The ground under the roads carried on to a smaller ring (#737), over the old ring and its island.
            if (MapSession.HasMap && !plan.Below)
            {
                foreach ((Bezier3 curve, float halfWidth) in plan.Extensions) GradeExtension(MapSession.Current, curve, halfWidth, context, ref grading, apply: true);
            }

            if (plan.Below) KeepCutRoads(em, plan, cuts); // for its undo (#1679)
            List<RingJunction> ringJunctions = RingJunctions(em, plan.Replaces); // #1653: what the player set round the old ring
            var entries = new List<RingEntry>();

            // The roads, cut back to the ring. New pieces first, so their outer nodes are kept.
            foreach (RoundaboutCut cut in cuts)
            {
                List<RoadBridgeSpan> bridges = ReadBridgeSpans(em, cut.Segment);
                List<RoadBridgePier> bridgePiers = ReadBridgePiers(em, cut.Segment);
                bool dated = em.HasComponent<RoadBuilt>(cut.Segment);
                RoadBuilt built = dated ? em.GetComponentData<RoadBuilt>(cut.Segment) : default;
                bool tunnelled = em.HasComponent<RoadTunnel>(cut.Segment);
                RoadTunnel tunnel = tunnelled ? em.GetComponentData<RoadTunnel>(cut.Segment) : default;
                TunnelRunning running = TunnelRunning.Of(em, cut.Segment);   // its mouths, and the works on them and its fittings (#1763)
                bool underWorks = em.HasComponent<RoadWorks>(cut.Segment);
                RoadWorks works = underWorks ? em.GetComponentData<RoadWorks>(cut.Segment) : default;
                string name = StreetNameEditor.Get(em, cut.Segment); // #566: the pieces outside the ring keep the street's name
                uint street = StreetEditor.StreetOf(em, cut.Segment); // #627: and its street
                RoadModalFilter filter = em.HasComponent<RoadModalFilter>(cut.Segment) ? em.GetComponentData<RoadModalFilter>(cut.Segment) : default;
                List<LaneControlEntry> controls = LaneControlEditor.Get(em, cut.Segment);
                Bezier3 whole = em.GetComponentData<RoadSegment>(cut.Segment).Curve; // as its stops were drawn on it: cut.Data's may be carried on (#737)
                List<Transport.TransportEditor.TakenStreetStop> streetStops = Transport.TransportEditor.TakeStreetStopsClearOf(em, cut.Segment, c, spec.OuterRadius); // #1608
                var pieces = new List<Entity>();
                Entity firstPiece = Entity.Null, lastPiece = Entity.Null; // the pieces at the road's own ends, which keep its filters there (#737)

                // None of the tunnel is inside the ring, so the pieces kept share all its upkeep and load.
                float keptRange = 0f, sharedRange = 0f;
                foreach ((float t0, float t1) in OutsidePieces(cut))
                {
                    keptRange += t1 - t0;
                }

                foreach ((float t0, float t1) in OutsidePieces(cut))
                {
                    Entity start = t0 <= 0f ? cut.Data.Start : armNode[cut.Arms[cut.Crossings.IndexOf(t0)]];
                    Entity end = t1 >= 1f ? cut.Data.End : armNode[cut.Arms[cut.Crossings.IndexOf(t1)]];
                    if (start == end)
                    {
                        continue;
                    }

                    Bezier3 piece = cut.Data.Curve.Sub(t0, t1).WithEnds(Position(em, start), Position(em, end));
                    if (cut.Extended || plan.Below) piece = ExtendedHeights(piece, cut.Data.Vertical);
                    Entity kept = CreateSegment(em, start, end, piece, cut.Section, cut.Data.Vertical);
                    SegmentSides.Set(em, kept, SegmentSides.Of(em, cut.Segment));   // #1729: an arm keeps its road's sides
                    CopyBridges(em, bridges, cut.Own(t0), cut.Own(t1), kept);
                    CopyPiers(em, bridgePiers, cut.Own(t0), cut.Own(t1), kept);
                    BridgeOperations.CarryOver(cut.Segment, kept);   // #1765: nor does a roundabout
                    LaneControlEditor.CarryOverSplit(em, controls, kept, Entity.Null);
                    if (t0 <= 0f || (cut.StartOnRing && firstPiece == Entity.Null)) firstPiece = kept;
                    if (t1 >= 1f || cut.EndOnRing) lastPiece = kept;
                    StreetNameEditor.Carry(em, name, street, kept);
                    pieces.Add(kept);

                    // As old as the road it came from, or cutting a road would renew its demolition refund.
                    if (dated) em.SetComponentData(kept, built);
                    else if (em.HasComponent<RoadBuilt>(kept)) em.RemoveComponent<RoadBuilt>(kept);
                    if (underWorks) em.AddComponentData(kept, works);   // still being built or worked on (RoadWorksSystem)
                    if (tunnelled)
                    {
                        // By share of what is kept, so the pieces add up to the whole; entrances where the segment's own ends are kept.
                        float before = sharedRange;
                        sharedRange += t1 - t0;
                        RoadTunnel share = tunnel.Part(before / keptRange, math.min(1f, sharedRange / keptRange));
                        if (t0 <= 0f) (share.PortalStart, share.HoodStart) = (tunnel.PortalStart, tunnel.HoodStart);
                        else (share.PortalStart, share.HoodStart) = (TunnelPortalKind.Auto, 0f);
                        if (t1 >= 1f) (share.PortalEnd, share.HoodEnd) = (tunnel.PortalEnd, tunnel.HoodEnd);
                        else (share.PortalEnd, share.HoodEnd) = (TunnelPortalKind.Auto, 0f);
                        em.AddComponentData(kept, share);
                        TunnelRunning.Put(em, kept, running.Part((t1 - t0) / keptRange, start: t0 <= 0f, end: t1 >= 1f));
                    }

                    touched.Add(start);
                    touched.Add(end);
                }

                Transport.TransportEditor.CarryOverStreetStops(em, streetStops, whole, cut.Section, pieces); // #1608: they stay where they stand
                KeepEndFilters(em, filter, firstPiece, lastPiece);
                JunctionEditor.CarryOverSplit(em, cut.Segment, cut.Data, cut.Section, controls, firstPiece, lastPiece); // #1626: the junctions at its far ends keep what was set there
                if (cut.StartOnRing) entries.Add(EntryAt(em, cut, cut.Data.Start, firstPiece, atStart: true, armNode));
                if (cut.EndOnRing) entries.Add(EntryAt(em, cut, cut.Data.End, lastPiece, atStart: false, armNode));
            }

            foreach (RoundaboutCut cut in cuts)
            {
                if (em.Exists(cut.Segment))
                {
                    RemoveSegment(em, cut.Segment, touched, removeOrphanNodes: true);
                }
            }

            RemoveOldRing(em, plan.Replaces, touched); // #737

            RoadTunnel cavern = default;
            if (plan.Below) cavern = CavernTunnel(em, plan, context); // #1679

            // The ring, one-way in the direction of travel.
            var structures = default(RoadGrading.StructureResult);
            float turned = 0f;
            for (int i = 0; i < angles.Count; i++)
            {
                Entity from = ringNodes[i];
                Entity to = ringNodes[(i + 1) % angles.Count];
                float sweep = RoundaboutDesign.Sweep(angles[i], angles[(i + 1) % angles.Count], anticlockwise);
                Bezier3 arc = RoundaboutDesign.Arc(c, spec.CentreRadius, angles[i], angles[i] + sweep)
                    .WithEnds(Position(em, from), Position(em, to));
                Entity segment = CreateSegment(em, from, to, arc, ring, plan.Below ? RoadVerticalMode.ConstantSlopeTunnel : RoadVerticalMode.FollowTerrain);
                plan.RingSegments.Add(segment);
                if (plan.Replaces != null) StreetNameEditor.Carry(em, plan.Replaces.Name, plan.Replaces.Street, segment); // #737
                if (plan.Below)
                {
                    // Each piece carries its share of the cavern's upkeep, load and equipment, by its part of the ring.
                    float round = 2f * math.PI, share = math.abs(sweep) / round;
                    em.AddComponentData(segment, cavern.Part(math.saturate(turned / round), i == angles.Count - 1 ? 1.0 : math.saturate(turned / round + share)));
                    turned += math.abs(sweep);
                    continue; // nothing of it reaches the surface
                }

                GradeSegment(em, segment, ring.HalfWidth, ring.HalfWidth * 2f, context, ref grading, ref structures);
            }

            if (!plan.Below) FellFor(RingWood(plan, angles, anticlockwise), ring, context, ref grading); // #1823
            foreach (Entity s in plan.RingSegments) SegmentSides.Set(em, s, plan.Sides); // #1729
            plan.SettingsDropped = CarryRingSettings(em, ringJunctions, entries, plan.RingSegments, out List<Entity> carried);
            Commit(em, touched);
            plan.SettingsDropped |= DropUnfitLaneRules(em, carried);
            return true;
        }

        /// <summary>The parameter ranges of a cut road that lie outside the ring.</summary>
        static IEnumerable<(float t0, float t1)> OutsidePieces(RoundaboutCut cut)
        {
            var bounds = new List<float> { 0f };
            bounds.AddRange(cut.Crossings);
            bounds.Add(1f);
            bool inside = cut.StartInside;
            for (int i = 0; i + 1 < bounds.Count; i++)
            {
                if (!inside)
                {
                    yield return (bounds[i], bounds[i + 1]);
                }

                inside = !inside;
            }
        }

        /// <summary>Gives the piece of a cut road between t0 and t1 the parts of its bridges that fall on it.</summary>
        static void CopyBridges(EntityManager em, List<RoadBridgeSpan> spans, float t0, float t1, Entity piece)
        {
            if (spans == null)
            {
                return;
            }

            DynamicBuffer<RoadBridgeSpan> kept = em.AddBuffer<RoadBridgeSpan>(piece);
            foreach (RoadBridgeSpan s in spans)
            {
                float from = math.max(s.T0, t0), to = math.min(s.T1, t1);
                if (to > from + 1e-5f)
                {
                    kept.Add(s.Over((from - t0) / (t1 - t0), (to - t0) / (t1 - t0)));
                }
            }
        }

        /// <summary>Distance of the curve at t from the ring's centre line on XZ (negative inside).</summary>
        static float Radial(in Bezier3 curve, float t, float3 centre, float radius) =>
            math.sqrt(Bezier3.DistanceSqXZ(curve.Position(t), centre)) - radius;

        static float Bisect(in Bezier3 curve, float t0, float t1, float3 centre, float radius)
        {
            bool inside0 = Radial(curve, t0, centre, radius) < 0f;
            for (int i = 0; i < 30; i++)
            {
                float mid = (t0 + t1) * 0.5f;
                if ((Radial(curve, mid, centre, radius) < 0f) == inside0)
                {
                    t0 = mid;
                }
                else
                {
                    t1 = mid;
                }
            }

            return (t0 + t1) * 0.5f;
        }

        static RoadClass Bigger(RoadClass a, RoadClass b)
        {
            static int Rank(RoadClass r) => r switch
            {
                RoadClass.Trunk => 4,
                RoadClass.Motorway => 3,
                RoadClass.Arterial => 3,
                RoadClass.Collector => 2,
                RoadClass.Rural => 2,
                RoadClass.Local => 1,
                _ => 0,
            };

            RoadClass rb = b == RoadClass.Motorway ? RoadClass.Arterial : b;
            return Rank(rb) > Rank(a) ? rb : a;
        }
    }
}
