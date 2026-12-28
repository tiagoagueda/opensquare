using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>A pier, tower leg or abutment of a built bridge on the ground plan, and the height it reaches (#1765).</summary>
    public struct SupportBox
    {
        public PlanBox Plan;

        /// <summary>World Y of its top: the deck's surface, or the top of a tower beside it.</summary>
        public float Top;

        /// <summary>A leg placed for the street below: it may stand in a median or on a verge.</summary>
        public bool Placed;
    }

    /// <summary>
    /// Where the supports of a segment's bridge stand (#1765), for whatever passes or is put below it: one place for
    /// roads, buildings and foundations to ask. Derived from the kept spans and placed piers; never saved.
    /// </summary>
    public static class BridgeSupports
    {
        /// <summary>How far a tower's legs stand outside the deck's edge, metres, their own thickness counted (as <c>RoadMeshBuilder</c> draws them).</summary>
        public const float TowerOutside = 1.75f;

        /// <summary>Whether a span hangs from towers at its ends that stand beside the deck.</summary>
        public static bool HasTowers(BridgeType type) => type == BridgeType.CableStayed || type == BridgeType.Suspension || type == BridgeType.VerticalLift;

        /// <summary>Adds the supports of a segment's bridges, <paramref name="half"/> metres wide each side, in order along it.</summary>
        public static void Of(EntityManager em, Entity segment, in RoadSegment data, float half, List<SupportBox> into)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!spans.IsCreated) return;
            DynamicBuffer<RoadBridgePier> piers = KeptBridges.PiersOf(em, segment);
            for (int k = 0; k < spans.Length; k++)
            {
                RoadBridgeSpan span = spans[k];
                bool joined = k > 0 && math.abs(span.T0 - spans[k - 1].T1) <= KeptBridges.Tolerance;
                Add(data, piers, span.T0, half, math.max(Tower(span, data.Length), joined ? Tower(spans[k - 1], data.Length) : 0f), into);
                bool ends = k == spans.Length - 1 || math.abs(spans[k + 1].T0 - span.T1) > KeptBridges.Tolerance;
                if (ends) Add(data, piers, span.T1, half, Tower(span, data.Length), into);
            }
        }

        static float Tower(in RoadBridgeSpan span, float length) =>
            HasTowers(span.Type) ? BridgeRules.Current.TowerHeight(span.Type, (span.T1 - span.T0) * length, span.Form) : 0f;

        static void Add(in RoadSegment data, DynamicBuffer<RoadBridgePier> piers, float t, float half, float tower, List<SupportBox> into)
        {
            float3 at = data.Curve.Position(t);
            float2 along = math.normalizesafe(data.Curve.Direction(t).xz, new float2(1f, 0f));
            var axis = new Vector2(along.x, along.y);
            if (tower <= 0f && KeptBridges.TryPier(piers, t, out RoadBridgePier pier))
            {
                into.Add(Leg(at, along, pier.Left));
                if (pier.Form == PierForm.Portal) into.Add(Leg(at, along, pier.Right));
                return;
            }

            into.Add(new SupportBox
            {
                Plan = new PlanBox(new Vector2(at.x, at.z), axis, OverheadStructures.PierHalfThickness, tower > 0f ? half + TowerOutside : half),
                Top = at.y + tower,
            });
        }

        /// <summary>Adds the beams of a segment's portals, <paramref name="half"/> metres of deck each side: they hang under the deck and reach past it to their legs.</summary>
        public static void Beams(EntityManager em, Entity segment, in RoadSegment data, float half, List<OverheadDeck> into)
        {
            DynamicBuffer<RoadBridgePier> piers = KeptBridges.PiersOf(em, segment);
            if (!piers.IsCreated) return;
            foreach (RoadBridgePier pier in piers)
            {
                if (pier.Form != PierForm.Portal) continue;
                float3 at = data.Curve.Position(pier.T);
                float2 along = math.normalizesafe(data.Curve.Direction(pier.T).xz, new float2(1f, 0f)), right = new float2(along.y, -along.x);
                float from = math.min(-half * 0.8f, pier.Left - PlacedPier.HalfAcross), to = math.max(half * 0.8f, pier.Right + PlacedPier.HalfAcross);
                float2 middle = at.xz + right * ((from + to) * 0.5f);
                into.Add(new OverheadDeck(new PlanBox(new Vector2(middle.x, middle.y), new Vector2(along.x, along.y), PlacedPier.HalfAlong * 1.2f, (to - from) * 0.5f),
                    at.y - RoadEngineering.DeckDepth - BridgeRules.Current.PortalBeamDepth(pier.Right - pier.Left)));
            }
        }

        static SupportBox Leg(float3 at, float2 along, float offset)
        {
            float2 p = at.xz + new float2(along.y, -along.x) * offset;
            return new SupportBox
            {
                Plan = new PlanBox(new Vector2(p.x, p.y), new Vector2(along.x, along.y), PlacedPier.HalfAlong, PlacedPier.HalfAcross),
                Top = at.y,
                Placed = true,
            };
        }

        /// <summary>
        /// Whether the pier under a segment's end in the air is this segment's to draw and found: pieces of one bridge
        /// that meet there share it: the one whose pier was placed for a street below has it, then the widest, then the
        /// first in the city's order.
        /// </summary>
        public static bool OwnsEnd(EntityManager em, Entity segment, bool atStart)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            Entity node = atStart ? data.Start : data.End;
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node) || RoadNetworkEditor.IsCarriedDeck(em, segment, out _)) return true;
            float half = SegmentCrossSection.HalfWidth(em, segment);
            bool placed = PlacedAt(em, segment, atStart);
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (s.Segment == segment || !em.Exists(s.Segment) || !SpanMeets(em, s.Segment, node) || RoadNetworkEditor.IsCarriedDeck(em, s.Segment, out _)) continue;
                bool theirs = PlacedAt(em, s.Segment, em.GetComponentData<RoadSegment>(s.Segment).Start == node);
                if (theirs != placed)
                {
                    if (theirs) return false;
                    continue;
                }

                float other = SegmentCrossSection.HalfWidth(em, s.Segment);
                if (other > half + 0.01f || (math.abs(other - half) <= 0.01f && RoadNetworkEditor.CompareOrder(em, s.Segment, segment) < 0)) return false;
            }

            return true;
        }

        static bool PlacedAt(EntityManager em, Entity segment, bool atStart) => KeptBridges.TryPier(KeptBridges.PiersOf(em, segment), atStart ? 0f : 1f, out _);

        /// <summary>Whether a segment's bridge reaches one of its nodes.</summary>
        public static bool SpanMeets(EntityManager em, Entity segment, Entity node)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!spans.IsCreated || spans.Length == 0) return false;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            return (data.Start == node && spans[0].T0 <= KeptBridges.Tolerance) || (data.End == node && spans[spans.Length - 1].T1 >= 1f - KeptBridges.Tolerance);
        }
    }
}
