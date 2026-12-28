using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A built road changed in place against bridges (#1765): one that passes under a bridge keeps clear of its piers and
    /// underside as a new one does, and what a bridge carries keeps to its grade, its curve and its width. A change is
    /// refused only for what it makes worse, so what stands already, imported or from an older game, can still be changed.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>Why a segment may not become another section for the bridges over or under it, English marked for translation, or null.</summary>
        public static string BridgeSectionRefusal(EntityManager em, Entity segment, CrossSection to)
        {
            if (to == null || ImportsAsMapped || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return null;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            CrossSection from = SegmentCrossSection.Read(em, segment);
            return StructureRefusal(em, segment, from, to) ?? UnderRefusal(em, segment, data, from, to) ?? (em.HasBuffer<RoadBridgeSpan>(segment) && em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true).Length > 0
                ? CarryRefusal(em, segment, data, from, to) : null);
        }

        /// <summary>As the other, for the segments of a landmark's deck: the first refusal.</summary>
        public static string BridgeSectionRefusal(EntityManager em, List<Entity> segments, CrossSection to)
        {
            foreach (Entity segment in segments)
            {
                if (BridgeSectionRefusal(em, segment, to) is string refusal) return refusal;
            }

            return null;
        }

        /// <summary>The bridges over it: wider, it may run into a pier; as a railway or with wires, it may need more room than there is.</summary>
        static string UnderRefusal(EntityManager em, Entity segment, in RoadSegment data, CrossSection from, CrossSection to)
        {
            if (to.HalfWidth <= from.HalfWidth + 0.01f && SectionClearance.Over(to) <= SectionClearance.Over(from) + 0.01f && RailSections.RailOf(to) == null) return null;
            float3[] profile = RoadGrading.CurveProfile(data.Curve);
            bool[] inTunnel = data.Vertical.Tunnels() && MapSession.HasMap ? Underground.UndergroundTunnels.InTunnel(em, segment, MapSession.Current, profile) : null;
            var points = new List<(float3 p, float3 dir)>();
            for (int k = 1; k < profile.Length; k++) Along(points, profile[k - 1], profile[k], InTunnel(inTunnel, k) || InTunnel(inTunnel, k - 1));
            UnderBridges now = Under(em, points, from, segment), then = Under(em, points, to, segment);
            if (then.Pier && !now.Pier) return BridgeRefusals.PierUnder;
            return then.Short > now.Short + OverheadClearance.Tolerance ? BridgeRefusals.LowUnder : null;
        }

        /// <summary>The bridge it is on: as steep and as tightly curved as what it would carry allows, no span that opens under a maglev, and clear of what is below when wider.</summary>
        static string CarryRefusal(EntityManager em, Entity segment, in RoadSegment data, CrossSection from, CrossSection to)
        {
            DynamicBuffer<RoadBridgeSpan> kept = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true);
            bool opens = false, carried = IsCarriedDeck(em, segment, out _);
            foreach (RoadBridgeSpan s in kept) opens |= s.Type.IsMovable();
            if (opens && !CanOpen(to) && CanOpen(from)) return BridgeRefusals.CannotOpen;

            // Its design may be only for some traffic, or only so wide (a second deck is on its structure's, checked when it was added).
            for (int i = 0; i < kept.Length && !carried; i++)
            {
                BridgeFormSpec design = BridgeRules.Current.FormOf(kept[i].Type, kept[i].Form);
                if (BridgeChoice.Refusal(design, 0f, BridgeTraffic.Of(to), 0, !design.BentOnly, to.HalfWidth * 2f) is BridgeIssue issue
                    && BridgeChoice.Refusal(design, 0f, BridgeTraffic.Of(from), 0, !design.BentOnly, from.HalfWidth * 2f)?.Kind != issue.Kind)
                {
                    return RoadPlanText.Why(new RoadPlan { Issue = RoadPlan.Problem.Bridge, BridgeIssue = issue }, to);
                }
            }

            if (BridgeOperations.LinesRefusal(em, segment, from, to) is string lines) return lines;
            float3[] profile = RoadGrading.CurveProfile(data.Curve);
            if (!IgnoreDesignRules && !s_AsItStood)
            {
                float grade = GradeOnBridge(profile, kept), most = MaxGradeOf(to, bridged: true);
                if (grade > most + ImportGores.GradeSlack && most < MaxGradeOf(from, bridged: true) - 1e-4f) return BridgeRefusals.TooSteep;
                if (RailSections.RailOf(to) is RailCrossSection rail)
                {
                    float least = RailRules.Current.MinCurveRadius(rail.Kind, 0f, rail.GaugeMm), radius = RailSections.MinRadius(data.Curve);
                    float before = RailSections.RailOf(from) is RailCrossSection was ? RailRules.Current.MinCurveRadius(was.Kind, 0f, was.GaugeMm) : 0f;
                    if (radius < least && least > before) return BridgeRefusals.TooTight;
                }
            }

            if (to.HalfWidth <= from.HalfWidth + 0.01f) return null;
            List<BridgeIssue> now = Recheck(em, segment, data, profile, from.HalfWidth), then = Recheck(em, segment, data, profile, to.HalfWidth);
            foreach (BridgeIssue issue in then)
            {
                if (!now.Exists(o => o.Kind == issue.Kind && math.abs(o.At - issue.At) < 10f && o.Short >= issue.Short - OverheadClearance.Tolerance)) return BridgeRefusals.WiderOver;
            }

            return null;
        }

        /// <summary>The steepest a segment climbs on its bridges, from one point of its profile to the next: its ways to them, and down into a tunnel, are their own.</summary>
        static float GradeOnBridge(float3[] profile, DynamicBuffer<RoadBridgeSpan> kept)
        {
            float steepest = 0f;
            for (int k = 1; k < profile.Length; k++)
            {
                if (!KeptBridges.Covers(kept, (k - 0.5f) / (profile.Length - 1))) continue;
                float run = math.distance(profile[k].xz, profile[k - 1].xz);
                if (run > 1e-3f) steepest = math.max(steepest, math.abs(profile[k].y - profile[k - 1].y) / run);
            }

            return steepest;
        }

        /// <summary>The steepest a section may climb (<see cref="LineGrade"/>, as a new road is planned); a path less on a bridge.</summary>
        static float MaxGradeOf(CrossSection section, bool bridged) =>
            bridged && section.Class == RoadClass.Footway && !section.IsStairs && section.Network == TrackNetwork.Road
                ? math.min(BridgeRules.Current.PathMaxGrade, LineGrade(section)) : LineGrade(section);

        /// <summary>
        /// A path for walking and cycling climbs less on a bridge than on the ground: a footbridge's ramp has its own
        /// limit (<see cref="BridgeRules.PathMaxGrade"/>). Steps have theirs, and an import is built as mapped.
        /// </summary>
        static void CheckPathOnBridge(RoadPlan plan, CrossSection section)
        {
            if (!plan.Valid || ImportsAsMapped || plan.NoGradeLimits || section.Class != RoadClass.Footway || section.IsStairs || section.Network != TrackNetwork.Road) return;
            float most = MaxGradeOf(section, bridged: true), grade = 0f;
            for (int k = 1; k < plan.Profile.Count; k++)
            {
                if (plan.PieceStarts.Contains(k) || !plan.OnStructure[k] || !plan.OnStructure[k - 1]) continue;
                float run = math.distance(plan.Profile[k].xz, plan.Profile[k - 1].xz);
                if (run > 1e-3f) grade = math.max(grade, math.abs(plan.Profile[k].y - plan.Profile[k - 1].y) / run);
            }

            if (grade <= most + ImportGores.GradeSlack) return;
            plan.Issue = RoadPlan.Problem.TooSteep;
            plan.Grade = grade;
            plan.MaxGrade = most;
        }

        /// <summary>What is wrong with a segment's bridge as it stands, were its deck <paramref name="halfWidth"/> metres wide each side.</summary>
        static List<BridgeIssue> Recheck(EntityManager em, Entity segment, in RoadSegment data, float3[] profile, float halfWidth)
        {
            halfWidth = KeptBridges.DeckHalf(em, segment, halfWidth);
            var path = new BridgePath(profile);
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            bool[] inTunnel = map != null && data.Vertical.Tunnels() ? Underground.UndergroundTunnels.InTunnel(em, segment, map, profile) : null;
            List<BridgeObstacle> obstacles = Obstacles(em, data.Curve, path, halfWidth, segment, inTunnel, new List<RoadNear>());
            return BridgeDesigner.Recheck(path.Stations(map), obstacles, BuiltDesign(em, segment, path));
        }

        /// <summary>A built segment's bridges as the designer gave them: its kept spans, end to end, and its placed piers.</summary>
        static BridgeDesign BuiltDesign(EntityManager em, Entity segment, BridgePath path)
        {
            var design = new BridgeDesign();
            BridgeStructure structure = null;
            foreach (RoadBridgeSpan s in KeptBridges.Of(em, segment))
            {
                BridgeSpan span = s.Along(path.AlongAt(s.T0), path.AlongAt(s.T1));
                if (structure == null || span.From - structure.To > 0.05f)
                {
                    structure = new BridgeStructure { From = span.From };
                    design.Structures.Add(structure);
                }

                structure.Spans.Add(span);
                structure.To = span.To;
            }

            foreach (PlacedPier p in PlacedOf(em, segment, path))
            {
                foreach (BridgeStructure s in design.Structures)
                {
                    if (p.Along >= s.From - 0.05f && p.Along <= s.To + 0.05f) s.Placed.Add(p);
                }
            }

            return design;
        }

        /// <summary>A segment's piers placed for what is below them, in metres along its <paramref name="path"/> (#1765).</summary>
        public static List<PlacedPier> PlacedOf(EntityManager em, Entity segment, BridgePath path)
        {
            var list = new List<PlacedPier>();
            DynamicBuffer<RoadBridgePier> piers = KeptBridges.PiersOf(em, segment);
            for (int i = 0; piers.IsCreated && i < piers.Length; i++) list.Add(new PlacedPier(path.AlongAt(piers[i].T), piers[i].Form, piers[i].Left, piers[i].Right));
            return list;
        }
    }
}
