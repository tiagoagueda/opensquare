using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Streets of a city import that cross on two levels (issues #1205, #1206): while a piece is built with the streets it passes over
    /// or under (<see cref="OsmStreetPiece.Passes"/>), neither its crossings with them nor its ends are joined to them. A
    /// road drawn by the player has none, and is joined by its heights. A node of a road OSM joins the piece to at that end
    /// (<see cref="OsmStreetPiece.Joins"/>, #1238) is never taken for one of them.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        static IReadOnlyList<OsmStreetPass> s_Passes;
        static IReadOnlyList<OsmStreetJoin> s_Joins;

        /// <summary>Runs <paramref name="build"/> never joining the piece it builds to the streets it passes over or under.</summary>
        public static T WithPasses<T>(IReadOnlyList<OsmStreetPass> passes, System.Func<T> build) => WithPasses(passes, null, build);

        /// <summary>
        /// Runs <paramref name="build"/> never joining the piece it builds to the streets it passes over or under, the roads
        /// OSM joins it to at its ends (<paramref name="joins"/>, #1238) never taken for them.
        /// </summary>
        public static T WithPasses<T>(IReadOnlyList<OsmStreetPass> passes, IReadOnlyList<OsmStreetJoin> joins, System.Func<T> build)
        {
            IReadOnlyList<OsmStreetPass> was = s_Passes;
            IReadOnlyList<OsmStreetJoin> wasJoins = s_Joins;
            s_Passes = passes != null && passes.Count > 0 ? passes : null;
            s_Joins = s_Passes != null && joins != null && joins.Count > 0 ? joins : null;
            try
            {
                return build();
            }
            finally
            {
                s_Passes = was;
                s_Joins = wasJoins;
            }
        }

        /// <summary>Whether the piece being built passes over or under a road at a point of it (<see cref="WithPasses{T}"/>); <paramref name="over"/>: over it.</summary>
        static bool Passes(in Bezier3 road, float t, float3 at, out bool over)
        {
            over = false;
            if (s_Passes == null) return false;
            float3 d = road.Direction(t);
            if (!ImportPasses.Find(s_Passes, new NVector2(at.x, at.z), new NVector2(d.x, d.z), out OsmStreetPass pass)) return false;
            over = pass.Over;
            return true;
        }

        /// <summary>Whether a point of the piece being built is one of its crossings on two levels.</summary>
        static bool PassesAt(float3 at)
        {
            if (s_Passes == null) return false;
            foreach (OsmStreetPass pass in s_Passes)
            {
                if (ImportPasses.Find(s_Passes, new NVector2(at.x, at.z), pass.Other, out _)) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a node is only of roads the piece being built passes over or under: not one it may join. One with an arm
        /// OSM joins the piece to there is its own junction (<see cref="ImportPasses.PassedAtNode"/>, #1238), however that arm runs.
        /// </summary>
        static bool PassesNode(EntityManager em, Entity node)
        {
            if (s_Passes == null || !em.HasBuffer<NodeSegment>(node)) return false;
            float3 at = Position(em, node);
            var place = new NVector2(at.x, at.z);
            bool any = false;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!em.Exists(s.Segment) || !em.HasComponent<RoadSegment>(s.Segment)) continue;
                RoadSegment data = em.GetComponentData<RoadSegment>(s.Segment);
                float3 way = data.Curve.Direction(data.Start == node ? 0f : 1f);
                if (!ImportPasses.PassedAtNode(s_Passes, s_Joins, place, new NVector2(way.x, way.z))) return false;
                any = true;
            }

            return any;
        }

        /// <summary>The audit's words for two streets OSM has on two levels that stand too near each other where they cross, no deck between.</summary>
        static string TooNearDetail(EntityManager em, Entity segment, float tOnSegment, float tOnRoad, float3 point, float startHeight, float endHeight, RoadVerticalMode mode)
        {
            float mine = mode != RoadVerticalMode.FollowTerrain ? math.lerp(startHeight, endHeight, tOnRoad)
                : MapSession.HasMap ? MapSession.Current.HeightAt(point.xz) : 0f;
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##} m between two streets on two levels, not joined",
                math.abs(mine - em.GetComponentData<RoadSegment>(segment).Curve.Position(tOnSegment).y));
        }

        /// <summary>
        /// The streets already built that a piece passes over with room for a deck (<see cref="ImportLimits.LeastHeadroom"/> and the deck)
        /// between them and its <paramref name="line"/> (its height at a fraction of it), not in a real tunnel, whose roof carries
        /// it: where they cross it and how far their cuttings reach. Null for none. In the order of the piece's crossings.
        /// </summary>
        public static List<ImportPasses.Cut> CutsPassedOver(EntityManager em, in Bezier3 curve, IReadOnlyList<OsmStreetPass> passes, System.Func<float, float> line)
        {
            List<ImportPasses.Cut> cuts = null;
            if (passes == null) return null;
            float length = curve.Length();
            foreach (OsmStreetPass pass in passes)
            {
                if (!pass.Over) continue;
                var one = new[] { pass };
                var at = new float3(pass.At.X, 0f, pass.At.Y);
                float mine = curve.ClosestT(at);
                foreach ((Entity under, RoadSegment data) in SegmentsNear(em, new float4(at.x - 1f, at.z - 1f, at.x + 1f, at.z + 1f)))
                {
                    float t = data.Curve.ClosestT(at);
                    float3 on = data.Curve.Position(t), way = data.Curve.Direction(t);
                    if (!ImportPasses.Find(one, new NVector2(on.x, on.z), new NVector2(way.x, way.z), out _)) continue;
                    if (line(mine) - on.y < ImportLimits.LeastHeadroom + RoadEngineering.DeckDepth) continue;
                    float ground = MapSession.HasMap ? MapSession.Current.HeightAt(on.xz) : 0f;
                    if (data.InTunnelAt(t, ground, UndergroundTunnels.TunnelFrom(em, under))) continue;
                    cuts ??= new List<ImportPasses.Cut>();
                    cuts.Add(new ImportPasses.Cut(mine * length, ImportPasses.CutReach(pass.Along, pass.Other, SegmentCrossSection.HalfWidth(em, under))));
                }
            }

            return cuts;
        }

        /// <summary>
        /// Notes on each crossing of a piece over a sunk street already built whether that street lies in a tunnel there or in an open
        /// cutting (<see cref="OsmStreetPass.OtherSunk"/>): a short tunnel between two links on the ground is never as deep as its
        /// OSM level has it, and is built as a cutting (Almada). One not built yet keeps its OSM level.
        /// </summary>
        public static void NoteCuttings(EntityManager em, IReadOnlyList<OsmStreetPiece> pieces)
        {
            if (pieces == null || !MapSession.HasMap) return;
            foreach (OsmStreetPiece piece in pieces)
            {
                if (piece?.Passes == null) continue;
                for (int i = 0; i < piece.Passes.Length; i++)
                {
                    OsmStreetPass pass = piece.Passes[i];
                    if (!pass.Over || pass.OtherSunk >= 0f) continue;
                    var one = new[] { pass };
                    var at = new float3(pass.At.X, 0f, pass.At.Y);
                    foreach ((Entity under, RoadSegment data) in SegmentsNear(em, new float4(at.x - 1f, at.z - 1f, at.x + 1f, at.z + 1f)))
                    {
                        float t = data.Curve.ClosestT(at);
                        float3 on = data.Curve.Position(t), way = data.Curve.Direction(t);
                        if (!ImportPasses.Find(one, new NVector2(on.x, on.z), new NVector2(way.x, way.z), out _)) continue;
                        piece.Passes[i].OtherSunk = data.InTunnelAt(t, MapSession.Current.HeightAt(on.xz), UndergroundTunnels.TunnelFrom(em, under))
                            ? ImportPasses.Tunnelled : ImportPasses.Cutting;
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// The decks already built that a piece on the ground passes under, for <see cref="ImportPasses.Dug"/>: each crossing's deck, the
        /// most the piece may stand at under it to keep its class's headroom, and how far along it the deck reaches.
        /// In the order of the piece's crossings.
        /// </summary>
        public static List<ImportPasses.Deck> DecksPassedUnder(EntityManager em, in Bezier3 curve, IReadOnlyList<OsmStreetPass> passes, RoadClass roadClass)
        {
            List<ImportPasses.Deck> decks = null;
            if (passes == null) return null;
            float length = curve.Length();
            foreach (OsmStreetPass pass in passes)
            {
                if (pass.Over) continue;
                var one = new[] { pass };
                var at = new float3(pass.At.X, 0f, pass.At.Y);
                foreach ((Entity deck, RoadSegment data) in SegmentsNear(em, new float4(at.x - 1f, at.z - 1f, at.x + 1f, at.z + 1f)))
                {
                    if (!data.Vertical.Elevates()) continue;
                    float t = data.Curve.ClosestT(at);
                    float3 on = data.Curve.Position(t), way = data.Curve.Direction(t);
                    if (!ImportPasses.Find(one, new NVector2(on.x, on.z), new NVector2(way.x, way.z), out _)) continue;
                    float sine = math.abs(pass.Along.X * pass.Other.Y - pass.Along.Y * pass.Other.X);
                    float reach = SegmentCrossSection.HalfWidth(em, deck) / math.max(0.3f, sine) + DeckReach;
                    float most = on.y - RoadEngineering.DeckDepth - RoadEngineering.MinClearance(roadClass) - ImportLimits.RaiseMargin;
                    decks ??= new List<ImportPasses.Deck>();
                    decks.Add(new ImportPasses.Deck(curve.ClosestT(at) * length, reach, most));
                }
            }

            return decks;
        }
    }
}
