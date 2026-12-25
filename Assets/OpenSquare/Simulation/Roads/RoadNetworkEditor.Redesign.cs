using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    // A roundabout redesigned in place (issue #737): BuildRoundabout at a point inside a ring the
    // game built takes that ring away and builds the new design round the same centre, its roads
    // cut back to a bigger ring or carried on to a smaller one.
    public static partial class RoadNetworkEditor
    {
        /// <summary>No ring's segment lies further than this from a point within the ring, metres (the widest design's diameter and more).</summary>
        const float RingSearch = 40f;

        /// <summary>A roundabout that stands: its ring's segments and nodes, the circle they lie on, and its name.</summary>
        public sealed class StandingRing
        {
            public readonly HashSet<Entity> Segments = new HashSet<Entity>();
            public readonly HashSet<Entity> Nodes = new HashSet<Entity>();
            public float3 Centre;
            public float Radius;

            /// <summary>The ring's cross-section, and its design.</summary>
            public CrossSection Section;
            public RoundaboutSize Size;

            /// <summary>False when a piece of it is missing: the same design may then be built again.</summary>
            public bool Closed;

            /// <summary>False when what is left of the ring lies on no circle (its roads were moved): it can't be redesigned.</summary>
            public bool Whole;

            internal string Name = string.Empty;
            internal uint Street;
        }

        /// <summary>
        /// The roundabout <paramref name="p"/> lies in, on its ring or its island; null for none. Only rings
        /// the game built count (<see cref="RoundaboutDesign.IsRing"/>); one from a city import is plain
        /// one-way road.
        /// </summary>
        public static StandingRing RingAt(EntityManager em, float3 p)
        {
            var candidates = new List<Entity>();
            if (Indexed(em))
            {
                var near = new List<int>();
                float pad = RingSearch + IndexPad;
                s_SegmentGrid.Query(p.x - pad, p.z - pad, p.x + pad, p.z + pad, near);
                foreach (int key in near)
                {
                    Entity e = s_SegmentOf[key];
                    if (em.Exists(e) && em.HasComponent<RoadSegment>(e)) candidates.Add(e);
                }
            }
            else
            {
                using var query = em.CreateEntityQuery(typeof(RoadSegment));
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                foreach (Entity e in entities)
                {
                    float4 b = em.GetComponentData<RoadSegment>(e).Curve.BoundsXZ();
                    if (p.x >= b.x - RingSearch && p.x <= b.z + RingSearch && p.z >= b.y - RingSearch && p.z <= b.w + RingSearch) candidates.Add(e);
                }
            }

            candidates.Sort((a, b) => CompareOrder(em, a, b)); // the same ring on every machine (#1017)
            var seen = new HashSet<Entity>();
            foreach (Entity e in candidates)
            {
                if (seen.Contains(e) || !RoundaboutDesign.IsRing(SegmentCrossSection.Read(em, e))) continue;
                StandingRing ring = RingOf(em, e);
                seen.UnionWith(ring.Segments);
                if (!ring.Whole)
                {
                    foreach (Entity s in ring.Segments)
                    {
                        Bezier3 curve = em.GetComponentData<RoadSegment>(s).Curve;
                        float reach = ring.Section.HalfWidth;
                        if (Bezier3.DistanceSqXZ(curve.Position(curve.ClosestT(p)), p) <= reach * reach) return ring;
                    }
                }
                else if (Bezier3.DistanceSqXZ(ring.Centre, p) <= (ring.Radius + ring.Section.HalfWidth) * (ring.Radius + ring.Section.HalfWidth))
                {
                    return ring;
                }
            }

            return null;
        }

        /// <summary>The ring a segment of it belongs to: every ring segment joined to it, end to end.</summary>
        internal static StandingRing RingOf(EntityManager em, Entity first)
        {
            var ring = new StandingRing();
            var open = new Queue<Entity>();
            open.Enqueue(first);
            ring.Segments.Add(first);
            while (open.Count > 0)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(open.Dequeue());
                foreach (Entity node in new[] { data.Start, data.End })
                {
                    if (!ring.Nodes.Add(node)) continue;
                    foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                    {
                        if (!ring.Segments.Contains(s.Segment) && RoundaboutDesign.IsRing(SegmentCrossSection.Read(em, s.Segment)))
                        {
                            ring.Segments.Add(s.Segment);
                            open.Enqueue(s.Segment);
                        }
                    }
                }
            }

            // In persistent-id order, so the sums, the name and the design are the same on every machine (#1017).
            var ordered = new List<Entity>(ring.Segments);
            ordered.Sort((a, b) => CompareOrder(em, a, b));
            ring.Section = SegmentCrossSection.Read(em, ordered[0]);
            RoundaboutDesign.TryDesignOf(ring.Section, out ring.Size);
            var points = new List<float3>();
            foreach (Entity s in ordered)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(s).Curve;
                points.Add(curve.A);
                points.Add(curve.Position(0.5f));
                points.Add(curve.D);
                if (ring.Name.Length == 0)
                {
                    ring.Name = StreetNameEditor.Get(em, s);
                    ring.Street = StreetEditor.StreetOf(em, s);
                }
            }

            ring.Closed = ring.Segments.Count == ring.Nodes.Count;
            ring.Whole = RingGeometry.TryFit(points, out ring.Centre, out ring.Radius);
            return ring;
        }

        /// <summary>
        /// A road that meets the old ring, carried on inwards where the new ring's centre line lies
        /// nearer the centre than its end. What is in the way when it can't be: a road that would have to
        /// be bent is on a bridge, in a tunnel or a landmark's, or would come to lie in water, over another
        /// road or too far from where it ran.
        /// </summary>
        static RoundaboutPlan.Problem CarryOnToRing(EntityManager em, StandingRing old, float radius, RoundaboutCut cut)
        {
            cut.StartOnRing = old.Nodes.Contains(cut.Data.Start);
            cut.EndOnRing = old.Nodes.Contains(cut.Data.End);
            Bezier3 curve = cut.Data.Curve;
            float from = 0f, to = 1f;
            bool bend = false;
            if (cut.EndOnRing) bend |= !RingGeometry.TryCarryOn(curve, old.Centre, radius, out to);
            if (cut.StartOnRing)
            {
                bend |= !RingGeometry.TryCarryOn(curve.Reversed(), old.Centre, radius, out float back);
                from = 1f - back;
            }

            if (bend)
            {
                if (cut.Data.Vertical.Elevates() || cut.Data.Vertical.Tunnels() || em.HasComponent<Underground.RoadTunnel>(cut.Segment) ||
                    IsLandmarkDeck(em, cut.Segment)) return RoundaboutPlan.Problem.OnStructure;
                if (cut.EndOnRing) curve = RingGeometry.BentIn(curve, old.Centre, radius);
                if (cut.StartOnRing) curve = RingGeometry.BentIn(curve.Reversed(), old.Centre, radius).Reversed();
                if (!InsideMap(curve)) return RoundaboutPlan.Problem.OutsideMap;
                if (!IsBuildable(curve)) return RoundaboutPlan.Problem.Water;
                if (RingGeometry.Stray(cut.Data.Curve, curve, old.Centre, old.Radius + old.Section.HalfWidth) > RingGeometry.MaxStray ||
                    CrossesAnother(em, old, cut, curve))
                {
                    return RoundaboutPlan.Problem.RoadMoves;
                }

                cut.Data.Curve = curve;
                cut.Data.Length = curve.Length();

                // Drawn anew over its whole length, so all of it is graded.
                cut.OldFrom = 0f;
                cut.OldTo = 0f;
                cut.Extended = true;
                cut.Bent = true;
                return RoundaboutPlan.Problem.None;
            }

            if (from >= 0f && to <= 1f) return RoundaboutPlan.Problem.None;
            cut.From = from;
            cut.To = to;
            cut.OldFrom = (0f - from) / (to - from);
            cut.OldTo = (1f - from) / (to - from);
            cut.Data.Curve = RingGeometry.Range(curve, from, to);
            cut.Data.Length = cut.Data.Curve.Length();
            cut.Extended = true;
            return RoundaboutPlan.Problem.None;
        }

        /// <summary>Whether a road drawn anew as <paramref name="bent"/> would cross one outside the old ring that it does not cross now: they would lie over each other with no junction.</summary>
        static bool CrossesAnother(EntityManager em, StandingRing old, RoundaboutCut cut, in Bezier3 bent)
        {
            var now = new HashSet<Entity>();
            foreach (var crossing in CollectCrossings(em, cut.Data.Curve, cut.Data.Length, cut.Data.Start, cut.Data.End)) now.Add(crossing.segment);
            float within = old.Radius + old.Section.HalfWidth;
            foreach (var crossing in CollectCrossings(em, bent, bent.Length(), cut.Data.Start, cut.Data.End))
            {
                if (crossing.segment != cut.Segment && !old.Segments.Contains(crossing.segment) && !now.Contains(crossing.segment) &&
                    Bezier3.DistanceSqXZ(crossing.point, old.Centre) > within * within) return true;
            }

            return false;
        }

        /// <summary>The stretches of new road between where a carried-on road ended and the new ring, from what its pieces will be; for the bill and the grading.</summary>
        static void PlanExtensions(RoundaboutPlan plan, RoundaboutCut cut)
        {
            if (!cut.Extended) return;
            foreach ((float t0, float t1) in OutsidePieces(cut))
            {
                if (cut.Bent)
                {
                    plan.Extensions.Add((cut.Data.Curve.Sub(t0, t1), cut.Section.HalfWidth));
                    continue;
                }

                if (t0 < cut.OldFrom - 1e-5f) plan.Extensions.Add((cut.Data.Curve.Sub(t0, math.min(t1, cut.OldFrom)), cut.Section.HalfWidth));
                if (t1 > cut.OldTo + 1e-5f) plan.Extensions.Add((cut.Data.Curve.Sub(math.max(t0, cut.OldTo), t1), cut.Section.HalfWidth));
            }
        }

        /// <summary>Grades (or prices) one stretch of <see cref="RoundaboutPlan.Extensions"/>, from the ground at one end to the ground at the other.</summary>
        static void GradeExtension(TerrainMap map, in Bezier3 curve, float halfWidth, TerraformContext context, ref TerraformResult total, bool apply)
        {
            float3 a = OnGround(curve.A), d = OnGround(curve.D);
            TerraformResult r = RoadGrading.Grade(map, new RoadSegment { Curve = curve.WithEnds(a, d) }, halfWidth, a.y, d.y, context, out _, apply: apply);
            total.Volume += r.Volume;
            total.Cost += r.Cost;
            total.Cut += r.Cut;
            total.Fill += r.Fill;
        }

        /// <summary>The heights of a road carried on, its ends placed: along the ground it now lies on, or an even slope for one with a slope of its own.</summary>
        static Bezier3 ExtendedHeights(Bezier3 piece, RoadVerticalMode vertical)
        {
            piece.B.y = math.lerp(piece.A.y, piece.D.y, 1f / 3f);
            piece.C.y = math.lerp(piece.A.y, piece.D.y, 2f / 3f);
            return vertical == RoadVerticalMode.FollowTerrain && MapSession.HasMap ? FitToGround(piece) : piece;
        }

        /// <summary>The modal filters at a cut road's own ends stay there: at its start on the first piece, at its end on the last.</summary>
        static void KeepEndFilters(EntityManager em, RoadModalFilter filter, Entity first, Entity last)
        {
            if (first == last)
            {
                if (first != Entity.Null) ModalFilterEditor.Write(em, first, filter);
                return;
            }

            if (first != Entity.Null) ModalFilterEditor.Write(em, first, new RoadModalFilter { AtStart = filter.AtStart });
            if (last != Entity.Null) ModalFilterEditor.Write(em, last, new RoadModalFilter { AtEnd = filter.AtEnd });
        }

        /// <summary>Takes the ring a new design replaces away, its nodes with it.</summary>
        static void RemoveOldRing(EntityManager em, StandingRing old, HashSet<Entity> touched)
        {
            if (old == null) return;
            var ordered = new List<Entity>(old.Segments);
            ordered.Sort((a, b) => CompareOrder(em, a, b));
            foreach (Entity s in ordered) RemoveSegment(em, s, touched, removeOrphanNodes: true);
        }

        /// <summary>What taking the old ring away gives its owner back (positive) or costs (negative), cents: as a demolition (<see cref="RoadCostRules.DemolitionCents(long, long, long)"/>).</summary>
        static long RingDemolitionCents(EntityManager em, StandingRing old)
        {
            long cents = 0;
            bool clock = TryNow(em, out long now);
            foreach (Entity s in old.Segments)
            {
                float length = em.GetComponentData<RoadSegment>(s).Length;
                bool dated = em.HasComponent<RoadBuilt>(s);
                RoadBuilt built = dated ? em.GetComponentData<RoadBuilt>(s) : default;
                cents += RoadCostRules.Current.DemolitionCents(RoadCosts.Build(SegmentCrossSection.Read(em, s), length).Total,
                    dated && clock ? now - built.CalendarMs : -1, dated ? built.PaidFor(length) : -1);
            }

            return cents;
        }
    }
}
