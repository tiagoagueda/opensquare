using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>The bridges that funiculars and monorails run on (#1765): a plain slab for their rails or beams, held up as a road's bridge of the same design is.</summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// One run of spans under a line, <paramref name="halfWidth"/> metres wide each side of <paramref name="path"/> (the top
        /// of its deck). With <paramref name="seats"/> the beams of the line go on past its two ends and rest on their piers.
        /// </summary>
        public void AddLineDeck(BridgePath path, IReadOnlyList<BridgeSpan> spans, float halfWidth, bool seats)
        {
            if (spans == null || spans.Count == 0 || path.Points.Length < 2) return;
            bool onDeck = m_OnDeck;
            float edge = DeckEdgeDepth;
            m_OnDeck = true;
            DeckEdgeDepth = SlabDepth;
            try
            {
                BridgeRules rules = BridgeRules.Current;
                foreach (BridgeSpan s in spans)
                {
                    int subMesh = SubMeshOf(rules.FormOf(s.Type, s.Form).Material);
                    AddLineSlab(path, s.From, s.To, halfWidth, Upright(subMesh) ? PavementSubMesh : subMesh);
                }

                float from = spans[0].From, to = spans[spans.Count - 1].To;
                foreach (float side in new[] { -1f, 1f }) AddDeckEdge(path, BridgeEdge.Railing, side * (halfWidth - EdgeInset), from, to);
                AddBridges(path, spans, halfWidth);
                if (!seats) return;
                AddSeat(path, from, -1f, rules.DepthOverPier(spans[0].Type, spans[0].Length, spans[0].Form), halfWidth);
                BridgeSpan last = spans[spans.Count - 1];
                AddSeat(path, to, 1f, rules.DepthOverPier(last.Type, last.Length, last.Form), halfWidth);
            }
            finally
            {
                m_OnDeck = onDeck;
                DeckEdgeDepth = edge;
            }
        }

        void AddLineSlab(BridgePath path, float from, float to, float half, int subMesh)
        {
            int steps = math.max(1, (int)math.ceil((to - from) / 6f));
            float3 p0 = default, r0 = default;
            for (int k = 0; k <= steps; k++)
            {
                float along = math.lerp(from, to, k / (float)steps);
                float3 p = path.PositionAt(along), d = path.DirectionAt(along), r = Bezier3.RightOf(d) * half, under = Up(-SlabDepth);
                if (k == 0 || k == steps) AddQuadFacing(subMesh, p - r, p + r, p + r + under, p - r + under, k == 0 ? -d : d);
                if (k > 0)
                {
                    AddQuadFacing(subMesh, p0 - r0, p - r, p + r, p0 + r0, Up(1f));
                    AddQuadFacing(subMesh, p0 - r0 + under, p - r + under, p + r + under, p0 + r0 + under, Up(-1f));
                    AddQuadFacing(subMesh, p0 - r0, p - r, p - r + under, p0 - r0 + under, -r);
                    AddQuadFacing(subMesh, p0 + r0, p + r, p + r + under, p0 + r0 + under, r);
                }

                (p0, r0) = (p, r);
            }
        }

        /// <summary>The block on a bridge's end pier that the beam beyond the bridge rests on.</summary>
        void AddSeat(BridgePath path, float along, float outward, float depth, float half)
        {
            const float Length = 0.8f;
            float3 d = path.DirectionAt(along), flat = math.normalizesafe(new float3(d.x, 0f, d.z)) * outward, r = Bezier3.RightOf(d) * half * BridgePiers.HeadShare;
            float3 a = path.PositionAt(along), b = a + flat * Length, under = Up(-depth);
            AddQuadFacing(PavementSubMesh, a - r, b - r, b + r, a + r, Up(1f));
            AddQuadFacing(PavementSubMesh, a - r + under, b - r + under, b + r + under, a + r + under, Up(-1f));
            AddQuadFacing(PavementSubMesh, b - r, b + r, b + r + under, b - r + under, flat);
            AddQuadFacing(PavementSubMesh, a - r, b - r, b - r + under, a - r + under, -r);
            AddQuadFacing(PavementSubMesh, a + r, b + r, b + r + under, a + r + under, r);
        }
    }
}
