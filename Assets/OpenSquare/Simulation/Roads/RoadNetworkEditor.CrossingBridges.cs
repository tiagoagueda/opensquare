using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>How people come up to a footbridge that takes the place of a level crossing (#1765).</summary>
    public enum CrossingEnds : byte
    {
        /// <summary>The path itself climbs, as steep as a path on a bridge may.</summary>
        Ramps,

        /// <summary>Steps at both ends.</summary>
        Stairs,

        /// <summary>Steps and a street lift at both ends.</summary>
        Lifts,
    }

    /// <summary>A footbridge or cycle bridge in place of a level crossing, as planned.</summary>
    public sealed class CrossingBridgePlan
    {
        /// <summary>Why it cannot be (translated), or null.</summary>
        public string Reason;

        /// <summary>What is built: the ramps or steps, and the bridge between them.</summary>
        public readonly List<(FreePathRoad Road, CrossSection Section)> Roads = new List<(FreePathRoad Road, CrossSection Section)>();

        /// <summary>The path that crosses on the level now, whole segments, and the crossings on it.</summary>
        public readonly List<Entity> Path = new List<Entity>();
        public readonly List<Entity> Crossings = new List<Entity>();

        /// <summary>Where the new one leaves the old path and is back on it.</summary>
        public float3 From, To;

        /// <summary>The lifts, foot and landing on the deck, and their type; none without lifts.</summary>
        public readonly List<(float3 Foot, float3 Deck)> Lifts = new List<(float3 Foot, float3 Deck)>();
        public StreetLiftType Lift;

        /// <summary>Metres of it, ramps or steps included; the longest stretch without a pier and whether it is straight there.</summary>
        public float Length, LongestGap;
        public bool GapStraight = true;
        public BridgeSpan Main;

        /// <summary>What it carries and how wide it is: what the designs are offered by.</summary>
        public BridgeLoads Loads;
        public float Width;
    }

    /// <summary>A path taken over the road or railway it crosses on the level, in place (#1765).</summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>How much of the path on each side is looked at for its ramps, metres: a ramp's length and room to spare; and how near a second crossing is taken over with the first.</summary>
        const float RampReach = 200f, TogetherReach = 40f;

        /// <summary>Segments a plan looks past, as if they were gone: the path it takes the place of. Empty but while planning.</summary>
        static readonly HashSet<Entity> s_AsIfGone = new HashSet<Entity>();

        /// <summary>Plans made until this is disposed of are made as if <paramref name="segments"/> were gone.</summary>
        public static AsIfGoneScope AsIfGone(IEnumerable<Entity> segments)
        {
            s_AsIfGone.UnionWith(segments);
            return default;
        }

        public readonly struct AsIfGoneScope : IDisposable
        {
            public void Dispose() => s_AsIfGone.Clear();
        }

        static bool IsPath(CrossSection section) => section != null && section.Network == TrackNetwork.Road && section.Class == RoadClass.Footway;

        /// <summary>Whether a path crosses something else on the level at <paramref name="node"/>, and nothing more: what a footbridge can take the place of.</summary>
        public static bool IsPathCrossing(EntityManager em, Entity node) => PathArms(em, node, out Entity _, out Entity _, out int others) && others > 0;

        static bool PathArms(EntityManager em, Entity node, out Entity first, out Entity second, out int others)
        {
            first = second = Entity.Null;
            others = 0;
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return false;
            int paths = 0;
            foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!IsPath(SegmentCrossSection.Read(em, arm.Segment)))
                {
                    others++;
                    continue;
                }

                if (paths == 0) first = arm.Segment;
                else second = arm.Segment;
                paths++;
            }

            return paths == 2 && first != second;
        }

        /// <summary>
        /// A footbridge or cycle bridge in place of the crossing at <paramref name="node"/>: the path itself, raised over all it
        /// crosses there, with its <paramref name="ends"/>. The path's own steepness decides how far a ramp reaches; one that has
        /// no room is refused with what is missing.
        /// </summary>
        public static CrossingBridgePlan PlanCrossingBridge(EntityManager em, Entity node, CrossingEnds ends, in BridgeAsk ask, TerraformContext context)
        {
            var plan = new CrossingBridgePlan();
            if (!PathArms(em, node, out Entity first, out Entity second, out int others) || others == 0)
            {
                // TRANSLATORS: why a footbridge cannot take the place of a level crossing
                plan.Reason = Translations.T("No path crosses a road or railway on the level here.");
                return plan;
            }

            CrossSection section = SegmentCrossSection.Read(em, first), other = SegmentCrossSection.Read(em, second);
            if (other.HalfWidth > section.HalfWidth) section = other;
            plan.Loads = BridgeTraffic.Of(section);
            plan.Width = section.HalfWidth * 2f;
            CrossSection slope = section;
            if (ends != CrossingEnds.Ramps)
            {
                if (section.Has(LaneType.Biking))
                {
                    // TRANSLATORS: why a bridge for cycles cannot have stairs
                    plan.Reason = Translations.T("Cycles cannot climb stairs: give the bridge ramps.");
                    return plan;
                }

                slope = RoadPresets.Get(RoadPresets.Stairs);
            }

            plan.Crossings.Add(node);
            var before = new List<Bezier3>();
            var after = new List<Bezier3>();
            string reason = Follow(em, node, first, before, plan) ?? Follow(em, node, second, after, plan);
            if (reason != null)
            {
                plan.Reason = reason;
                return plan;
            }

            var pieces = new List<Bezier3>();
            for (int i = before.Count - 1; i >= 0; i--) pieces.Add(before[i].Reversed());
            pieces.AddRange(after);
            if (math.dot(math.normalizesafe(pieces[before.Count - 1].Direction(1f).xz), math.normalizesafe(pieces[before.Count].Direction(0f).xz)) < 0.5f)
            {
                // TRANSLATORS: why a footbridge cannot take the place of a level crossing
                plan.Reason = Translations.T("The path turns too sharply at the crossing for a bridge.");
                return plan;
            }

            using (AsIfGone(plan.Path))
            {
                foreach (FreePathRoad planned in PlanFreePath(em, pieces, section, ask, overAll: true, context, out plan.Reason, slope))
                {
                    FreePathRoad road = planned;
                    if (road.Vertical == RoadVerticalMode.FollowTerrain) continue; // the path as it is
                    bool level = math.abs((road.Shape.StartLevel ?? 0f) - (road.Shape.EndLevel ?? 0f)) < 0.02f;
                    road.Shape.Walls = !level && slope.IsStairs; // steps stand between walls: a bank as high would bury the foot of a lift beside them
                    plan.Roads.Add((road, level ? section : slope));
                }

                if (plan.Reason != null) return plan;
                if (plan.Roads.Count == 0)
                {
                    plan.Reason = Translations.T("No path crosses a road or railway on the level here.");
                    return plan;
                }

                plan.From = plan.Roads[0].Road.Curve.A;
                plan.To = plan.Roads[plan.Roads.Count - 1].Road.Curve.D;
                plan.Reason = CarryLines(em, plan, pieces, before.Count, context);
                if (plan.Reason != null) return plan;
                foreach ((FreePathRoad road, CrossSection its) in plan.Roads)
                {
                    RoadPlan piece = Plan(em, road.Curve, its, road.Vertical, context, shape: road.Shape);
                    if (!piece.Valid)
                    {
                        plan.Reason = RoadPlanText.Why(piece, its);
                        // TRANSLATORS: After the reason why a footbridge that is to take the place of a level crossing cannot carry a pipe or cable that lies under the path
                        if (piece.BridgeIssue.Kind == BridgeIssueKind.Lines) plan.Reason += " " + Translations.T("The lines under the path go with it: move them first.");
                        return plan;
                    }

                    plan.Length += road.Curve.Length();
                    foreach (BridgeDesign design in piece.Bridges)
                    {
                        if (design.LongestGap > plan.LongestGap) (plan.LongestGap, plan.GapStraight) = (design.LongestGap, design.GapStraight);
                        foreach (BridgeStructure s in design.Structures)
                        {
                            foreach (BridgeSpan span in s.Spans) if (span.Length > plan.Main.Length) plan.Main = span;
                        }
                    }
                }
            }

            if (ends == CrossingEnds.Lifts) plan.Reason = PlanLifts(em, plan, math.max(section.HalfWidth, slope.HalfWidth), context);
            return plan;
        }

        /// <summary>
        /// The pipes and cables under the stretch of path that goes, all of them laid along its ramps or steps and the bridge, so
        /// that nothing is cut; or why that cannot be. A line of the state goes only as the bulldozer lets it, and one that joins
        /// a line under what the path crosses would come loose from it up on the bridge. <paramref name="pieces"/> are the path
        /// from end to end, the first <paramref name="before"/> of them the first arm's.
        /// </summary>
        static string CarryLines(EntityManager em, CrossingBridgePlan plan, List<Bezier3> pieces, int before, TerraformContext context)
        {
            float from = AlongOf(pieces, plan.From), to = AlongOf(pieces, plan.To), at = 0f;
            var lines = new List<UndergroundModule>();
            for (int i = 0; i < pieces.Count; i++)
            {
                float start = at;
                at += pieces[i].Length();
                if (at <= from + 1f || start >= to - 1f) continue; // it stays as it is
                CrossSection section = SegmentCrossSection.Read(em, plan.Path[i < before ? before - 1 - i : i]);
                if (context != TerraformContext.ScenarioEditor && Utilities.UtilityEditor.RoadRemovalRefusal(section) is string states) return Translations.T(states);
                lines.AddRange(section.Modules);
            }

            if (lines.Count == 0) return null;
            foreach (Entity crossing in plan.Crossings)
            {
                foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(crossing, isReadOnly: true))
                {
                    if (plan.Path.Contains(arm.Segment)) continue;
                    foreach (UndergroundModule other in SegmentCrossSection.Read(em, arm.Segment).Modules)
                    {
                        // TRANSLATORS: why a footbridge cannot take the place of a level crossing: pipes or cables under the path are joined there with those under the road it crosses
                        if (lines.Exists(m => BoreLines.Joins(m, other))) return Translations.T("Pipes or cables under the path join those of the road it crosses, and a bridge would cut them apart: move them first.");
                    }
                }
            }

            for (int i = 0; i < plan.Roads.Count; i++) plan.Roads[i] = (plan.Roads[i].Road, BoreLines.Carrying(plan.Roads[i].Section, lines));
            return null;
        }

        /// <summary>How far along curves laid end to end a point on them lies, metres.</summary>
        static float AlongOf(List<Bezier3> pieces, float3 p)
        {
            float at = 0f, best = float.PositiveInfinity, along = 0f;
            foreach (Bezier3 piece in pieces)
            {
                float length = piece.Length(), t = piece.ClosestT(p), off = math.distance(piece.Position(t).xz, p.xz);
                if (off < best) (best, along) = (off, at + t * length);
                at += length;
            }

            return along;
        }

        /// <summary>The path away from the crossing along one arm, as curves from it outwards, to its next junction or far enough for a ramp; or why it cannot be raised.</summary>
        static string Follow(EntityManager em, Entity node, Entity arm, List<Bezier3> curves, CrossingBridgePlan plan)
        {
            float gone = 0f;
            float half = SegmentCrossSection.HalfWidth(em, arm);
            while (true)
            {
                if (IsLandmarkDeck(em, arm)) return Translations.T("Part of {0}: remove the landmark to remove its road.", LandmarkNameOf(em, arm));
                RoadSegment data = em.GetComponentData<RoadSegment>(arm);
                bool forward = data.Start == node;
                Bezier3 curve = forward ? data.Curve : data.Curve.Reversed();
                plan.Path.Add(arm);
                curves.Add(curve);
                gone += data.Length;
                Entity far = forward ? data.End : data.Start;
                if (gone >= RampReach || !PathArms(em, far, out Entity a, out Entity b, out int others) || plan.Crossings.Contains(far)) return null;
                if (others > 0 && gone > TogetherReach) return null;
                Entity next = a == arm ? b : a;
                CrossSection section = SegmentCrossSection.Read(em, next);
                if (plan.Path.Contains(next) || math.abs(section.HalfWidth - half) > 0.01f || section.IsStairs || em.HasBuffer<RoadBridgeSpan>(next)) return null;
                if (others > 0) plan.Crossings.Add(far);
                node = far;
                arm = next;
            }
        }

        /// <summary>A lift beside each end of the deck, on the side where it can stand; or why there is none.</summary>
        static string PlanLifts(EntityManager em, CrossingBridgePlan plan, float half, TerraformContext context)
        {
            bool editor = context == TerraformContext.ScenarioEditor;
            int year = editor ? 0 : Utilities.UtilityEditor.GameYear(em) ?? 0;
            int first = plan.Roads.FindIndex(IsLevel), last = plan.Roads.FindLastIndex(IsLevel);
            if (first < 0) return Translations.T(Translations.Mark("The two ends are nearly level: a lift needs a climb."));
            FreePathRoad from = plan.Roads[first].Road, to = plan.Roads[last].Road;
            float3 a = from.Curve.A, b = to.Curve.D;
            a.y = from.Shape.StartLevel ?? a.y;
            b.y = to.Shape.EndLevel ?? b.y;
            float low = math.min(MapSession.GroundHeight(a.x, a.z), MapSession.GroundHeight(b.x, b.z));
            string why = null;
            foreach (StreetLiftType type in StreetLifts.Types)
            {
                if (year > 0 && type.FirstYear > year) continue;
                if (plan.Lift != null && StreetLifts.BuildCostCents(type, a.y - low, half) >= StreetLifts.BuildCostCents(plan.Lift, a.y - low, half)) continue;
                var feet = new List<(float3, float3)>();
                string refused = Tower(type, a, -from.Curve.Direction(0f), plan.From) ?? Tower(type, b, to.Curve.Direction(1f), plan.To);
                why ??= refused;
                if (refused != null) continue;
                plan.Lift = type;
                plan.Lifts.Clear();
                plan.Lifts.AddRange(feet);

                string Tower(StreetLiftType lift, float3 deck, float3 outward, float3 foot)
                {
                    string no = null;
                    float3 right = Bezier3.RightOf(math.normalizesafe(new float3(outward.x, 0f, outward.z)));
                    for (int side = 1; side >= -1; side -= 2)
                    {
                        float3 at = deck + math.normalizesafe(new float3(outward.x, 0f, outward.z)) * (lift.Width * 0.5f) + right * (side * (half + lift.Depth * 0.5f + 0.5f));
                        at.y = MapSession.GroundHeight(at.x, at.z);
                        string wrong = StreetLiftEditor.DeckRefusal(em, lift, at, deck, foot);
                        if (wrong == null)
                        {
                            feet.Add((at, deck));
                            return null;
                        }

                        no ??= wrong;
                    }

                    return Translations.T(no);
                }
            }

            // TRANSLATORS: why a footbridge cannot have lifts: none had been invented yet
            return plan.Lift != null ? null : why ?? Translations.T("There are no street lifts yet in this year.");
        }

        static bool IsLevel((FreePathRoad Road, CrossSection Section) piece) => math.abs((piece.Road.Shape.StartLevel ?? 0f) - (piece.Road.Shape.EndLevel ?? 0f)) < 0.02f;

        /// <summary>
        /// Takes the path of <paramref name="plan"/> away between where the bridge starts and ends, and joins again what it
        /// crossed. False when the old path cannot be cut there; nothing is then changed but a joint in it.
        /// </summary>
        public static bool ClearCrossing(EntityManager em, CrossingBridgePlan plan)
        {
            Entity from = NodeAt(em, plan.From, 1f), to = NodeAt(em, plan.To, 1f);
            if (from == Entity.Null || to == Entity.Null || from == to) return false;
            var gone = new List<Entity>();
            var seen = new HashSet<Entity>();
            if (!Reach(em, plan.Crossings[0], from, to, gone, seen)) return false;
            foreach (Entity segment in gone) Bulldoze(em, segment);
            foreach (Entity crossing in plan.Crossings) JoinAgain(em, crossing);
            return true;
        }

        /// <summary>The path's segments from a crossing out to both ends; false when either is not reached.</summary>
        static bool Reach(EntityManager em, Entity crossing, Entity from, Entity to, List<Entity> gone, HashSet<Entity> seen)
        {
            if (!PathArms(em, crossing, out Entity a, out Entity b, out int _)) return false;
            int reached = 0;
            foreach (Entity start in new[] { a, b })
            {
                Entity node = crossing, arm = start;
                while (seen.Add(arm))
                {
                    gone.Add(arm);
                    RoadSegment data = em.GetComponentData<RoadSegment>(arm);
                    node = data.Start == node ? data.End : data.Start;
                    if (node == from || node == to)
                    {
                        reached++;
                        break;
                    }

                    if (!PathArms(em, node, out Entity c, out Entity d, out int _)) return false;
                    arm = c == arm ? d : c;
                }
            }

            return reached == 2;
        }
    }
}
