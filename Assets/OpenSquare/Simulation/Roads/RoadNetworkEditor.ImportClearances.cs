using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What the city import adjusts so that a motorway or trunk piece keeps its limits (#1238), before it builds it over
    /// them (RoadNetworkEditor.ImportOverLimit.cs): the decks already built over a road, which it is planned to pass under
    /// (<see cref="DecksOver"/>); the piers of those bridges, moved off it (<see cref="MovePiersFor"/>); and how far a
    /// refused bridge must rise (<see cref="RaiseNeeded"/>).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>Beside a deck's edge, how much further the road under it keeps its height, metres.</summary>
        const float DeckReach = 3f;

        /// <summary>
        /// The decks already built that pass over a road of the import on the ground, and the most it may stand at under each
        /// to keep its class's headroom (<see cref="ImportHeightPlan.Rules.Overheads"/>). Not a bridge that starts or ends at
        /// the road's own ends, nor one it would have to go down more than <see cref="ImportLimits.MostUnderDeck"/> for.
        /// In the order of their persistent ids, so every machine gets the same.
        /// </summary>
        public static List<ImportHeightPlan.Overhead> DecksOver(EntityManager em, OsmStreetPiece piece)
        {
            if (piece?.Profile == null || !MapSession.HasMap) return null;
            var curve = new Bezier3(new float3(piece.A.X, 0f, piece.A.Y), new float3(piece.B.X, 0f, piece.B.Y), new float3(piece.C.X, 0f, piece.C.Y), new float3(piece.D.X, 0f, piece.D.Y));
            float length = curve.Length();
            if (length < 1f) return null;
            List<ImportHeightPlan.Overhead> decks = null;
            var found = new List<RoadGeometry.Crossing>();
            foreach ((Entity deck, RoadSegment data) in SegmentsNear(em, curve.BoundsXZ()))
            {
                if (!data.Vertical.Elevates() || AtAnEnd(em, data.Start, curve) || AtAnEnd(em, data.End, curve)) continue;
                found.Clear();
                RoadGeometry.FindCrossings(curve, length, data.Curve, data.Length, found);
                foreach (RoadGeometry.Crossing c in found)
                {
                    float ground = MapSession.Current.HeightAt(c.Point.xz);
                    float most = data.Curve.Position(c.TB).y - RoadEngineering.DeckDepth - RoadEngineering.MinClearance(piece.Profile.Class) - ImportLimits.RaiseMargin;
                    // Not where the deck is at the road's own level: a junction, or an approach on the ground.
                    if (data.Curve.Position(c.TB).y - ground <= RoadEngineering.JoinTolerance || ground - most > ImportLimits.MostUnderDeck) continue;
                    float sine = math.abs(math.cross(curve.Direction(c.TA), data.Curve.Direction(c.TB)).y);
                    // Low and almost along it: a slip road beside its gore, not a road that passes under.
                    if (sine < 0.3f && data.Curve.Position(c.TB).y - ground < RoadEngineering.ViaductFrom) continue;
                    float reach = SegmentCrossSection.HalfWidth(em, deck) / math.max(0.3f, sine) + DeckReach;
                    decks ??= new List<ImportHeightPlan.Overhead>();
                    decks.Add(new ImportHeightPlan.Overhead(c.Point.x, c.Point.z, reach, most));
                }
            }

            return decks;
        }

        /// <summary>Whether a node stands at one of a curve's ends, within the import's join radius.</summary>
        static bool AtAnEnd(EntityManager em, Entity node, in Bezier3 curve)
        {
            float3 p = Position(em, node);
            return Bezier3.DistanceSqXZ(p, curve.A) < 0.25f || Bezier3.DistanceSqXZ(p, curve.D) < 0.25f;
        }

        /// <summary>The segments whose bounds meet a box (min.x, min.z, max.x, max.z), or all of them without the spatial index, by persistent id.</summary>
        static List<(Entity entity, RoadSegment data)> SegmentsNear(EntityManager em, float4 box)
        {
            var near = new List<Entity>();
            if (!NearSegments(em, box, near))
            {
                using var query = em.CreateEntityQuery(typeof(RoadSegment));
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                for (int i = 0; i < entities.Length; i++) near.Add(entities[i]);
            }

            near.Sort((x, y) => CompareOrder(em, x, y));
            var list = new List<(Entity, RoadSegment)>(near.Count);
            foreach (Entity e in near) list.Add((e, em.GetComponentData<RoadSegment>(e)));
            return list;
        }

        /// <summary>
        /// Moves the piers of the bridges already built over a road of the import that stand on it (#1238): each bridge is
        /// designed again with the road under it known, so a pier moves along the bridge or is left out where a longer span
        /// carries it. Kept as it was where no bridge can do that, or its deck would then hang lower over another road; and
        /// where it carries another deck. Heights at the road's ends as built, its mode <paramref name="mode"/>. Returns the bridges that now leave it room.
        /// </summary>
        public static int MovePiersFor(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode)
        {
            if (!MapSession.HasMap || section == null) return 0;
            float startHeight = curve.A.y, endHeight = curve.D.y;
            curve.A.y = curve.B.y = curve.C.y = curve.D.y = 0f;
            float length = curve.Length();
            var touched = new HashSet<Entity>();
            int moved = 0;
            var found = new List<RoadGeometry.Crossing>();
            foreach ((Entity bridge, RoadSegment data) in SegmentsNear(em, curve.BoundsXZ()))
            {
                if (!data.Vertical.Elevates() || !em.HasBuffer<RoadBridgeSpan>(bridge) || em.HasComponent<SharedStructure>(bridge)) continue;
                found.Clear();
                RoadGeometry.FindCrossings(curve, length, data.Curve, data.Length, found);
                var roads = new List<(float2 a, float2 d, float halfWidth)>();
                bool blocked = false;
                foreach (RoadGeometry.Crossing c in found)
                {
                    float ground = MapSession.Current.HeightAt(c.Point.xz);
                    float mine = mode == RoadVerticalMode.FollowTerrain ? ground : math.lerp(startHeight, endHeight, c.TA);
                    if (data.Curve.Position(c.TB).y - mine <= RoadEngineering.JoinTolerance) continue;   // over it, or level with it
                    blocked |= PierInTheWay(em, bridge, c.TB, section.HalfWidth);
                    float2 along = math.normalizesafe(curve.Direction(c.TA).xz, new float2(0f, 1f)) * CrossingStretch;
                    roads.Add((c.Point.xz - along, c.Point.xz + along, section.HalfWidth));
                }

                if (!blocked || !Respan(em, bridge, data, roads)) continue;
                bool clear = true;
                foreach (RoadGeometry.Crossing c in found) clear &= !PierInTheWay(em, bridge, c.TB, section.HalfWidth);
                if (clear) moved++;   // else the road is built over its limit, and the audit told
                touched.Add(data.Start);
                touched.Add(data.End);
            }

            if (touched.Count > 0) Commit(em, touched);   // its drawing and what reads its spans look again
            return moved;
        }

        /// <summary>How far each way a road under a bridge is taken as straight there, metres.</summary>
        const float CrossingStretch = 60f;

        /// <summary>Designs a built bridge's spans again with <paramref name="roads"/> under it, of the same kind; false, changing nothing, where that is worse.</summary>
        static bool Respan(EntityManager em, Entity bridge, in RoadSegment data, List<(float2 a, float2 d, float halfWidth)> roads)
        {
            TerrainMap map = MapSession.Current;
            float3[] profile = RoadGrading.CurveProfile(data.Curve);
            bool[] inTunnel = data.Vertical.Tunnels() ? Underground.UndergroundTunnels.InTunnel(em, bridge, map, profile) : null;
            float half = SegmentCrossSection.HalfWidth(em, bridge);
            BridgeStyle style = MovableStyle(em, bridge);
            Bezier3 line = data.Curve;
            BridgeDesign before = WithRoadsToCome(null, () => DesignBridges(em, map, line, profile, half, style, bridge, out _, inTunnel));
            BridgePath path = default;
            BridgeDesign after = WithRoadsToCome(roads, () => DesignBridges(em, map, line, profile, half, style, bridge, out path, inTunnel));
            if (!after.Valid && (!ImportLimits.LetsThrough(after.Issues) || before.Valid || Worst(after).Short > Worst(before).Short + ImportLimits.Rounding)) return false;
            StoreBridges(em, bridge, path, after);
            return true;
        }

        /// <summary>The style that designs a bridge's movable span again (#39), <see cref="BridgeStyle.Auto"/> for a fixed bridge.</summary>
        static BridgeStyle MovableStyle(EntityManager em, Entity bridge)
        {
            foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(bridge, isReadOnly: true))
            {
                switch (span.Type)
                {
                    case BridgeType.Bascule: return BridgeStyle.Bascule;
                    case BridgeType.Swing: return BridgeStyle.Swing;
                    case BridgeType.VerticalLift: return BridgeStyle.VerticalLift;
                }
            }

            return BridgeStyle.Auto;
        }

        /// <summary>Keeps on a refused plan how much higher it would have to pass over the road it crosses, when it is the upper one (#1238).</summary>
        static void NoteShortCrossing(EntityManager em, RoadPlan plan, Entity segment, float tOnSegment, float tOnRoad, float3 point,
            float startHeight, float endHeight, CrossSection section, RoadVerticalMode mode)
        {
            if (!mode.Elevates()) return;
            float over = math.lerp(startHeight, endHeight, tOnRoad) - em.GetComponentData<RoadSegment>(segment).Curve.Position(tOnSegment).y;
            if (over <= RoadEngineering.JoinTolerance) return;
            RoadClass below = em.HasComponent<RoadCrossSectionInfo>(segment) ? em.GetComponentData<RoadCrossSectionInfo>(segment).Class : RoadClass.Local;
            float lacks = RoadEngineering.MinClearance(below) + RoadEngineering.DeckDepth - over;
            if (lacks <= plan.CrossingShort) return;
            plan.CrossingShort = lacks;
            plan.CrossingAt = tOnRoad;
        }

        /// <summary>
        /// How much higher a refused bridge must stand to clear what is under it, metres (#1238, <see cref="ImportLimits.Raise"/>),
        /// and where along it (<paramref name="at"/>, 0 to 1); 0 when no raise helps.
        /// </summary>
        public static float RaiseNeeded(RoadPlan plan, out float at)
        {
            at = 0f;
            if (plan == null) return 0f;
            float raise = 0f;
            if (plan.Issue == RoadPlan.Problem.CrossingHeight && plan.CrossingShort > 0f)
            {
                raise = plan.CrossingShort + ImportLimits.RaiseMargin;
                at = plan.CrossingAt;
            }

            // The lengths of the plan's pieces, one after the other, to place each piece's faults along the whole.
            float total = 0f, best = -1f;
            for (int i = 0; i < plan.Bridges.Count && i < plan.PieceStarts.Count; i++)
            {
                float lift = ImportLimits.Raise(plan.Bridges[i].Issues, out float along);
                if (lift > raise)
                {
                    raise = lift;
                    best = total + along;
                }

                int end = i + 1 < plan.PieceStarts.Count ? plan.PieceStarts[i + 1] : plan.Profile.Count;
                for (int k = plan.PieceStarts[i] + 1; k < end; k++) total += math.distance(plan.Profile[k - 1].xz, plan.Profile[k].xz);
            }

            if (best >= 0f) at = total > 0f ? math.saturate(best / total) : 0f;
            return raise;
        }
    }
}
