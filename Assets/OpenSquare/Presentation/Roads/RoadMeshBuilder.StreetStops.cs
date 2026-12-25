using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The drawn street stops of a road (#1550, #1561, #1569), laid along its curve from
    /// <see cref="StreetStopDrawing"/>: the stop's box painted on its lane, and its raised kerb, ramps, raised road,
    /// build-out and platform as blocks over the road.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>Stops follow the street in pieces no longer than this, metres.</summary>
        const float StopPiece = 1.5f;

        readonly List<StopBlock> m_StopBlocks = new List<StopBlock>();
        readonly List<StopPaint> m_StopPaint = new List<StopPaint>();

        /// <summary>
        /// Adds the drawn <paramref name="stops"/> of a road along its whole <paramref name="curve"/> (they count metres from
        /// its start, trims included), after <see cref="AddSegment(in Bezier3, float, CrossSection, bool, bool)"/> with the same <see cref="StopShape"/>.
        /// </summary>
        public void AddStreetStops(in Bezier3 curve, CrossSection section, IReadOnlyList<StreetStopLook> stops, bool deck)
        {
            if (stops == null || stops.Count == 0) return;
            bool wasOnDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                var arc = new ArcLength(curve);
                PatternAlong(curve.D - curve.A);
                foreach (StreetStopLook stop in stops)
                {
                    m_StopPaint.Clear();
                    StreetStopDrawing.Paint(section, stop, m_StopPaint);
                    foreach (StopPaint paint in m_StopPaint) AddStopPaint(curve, arc, paint);
                    m_StopBlocks.Clear();
                    StreetStopDrawing.Blocks(section, stop, m_StopBlocks);
                    foreach (StopBlock block in m_StopBlocks) AddStopBlock(curve, arc, block);
                }
            }
            finally
            {
                m_OnDeck = wasOnDeck;
            }
        }

        /// <summary>A point of the street, metres along and across it, on the ground (or the deck) and not yet lifted.</summary>
        float3 StopPoint(in Bezier3 curve, ArcLength arc, float along, float across)
        {
            float t = arc.TAt(along);
            float3 p = curve.Position(t) + curve.Right(t) * across;
            return m_OnDeck ? p : Flat(p);
        }

        void AddStopPaint(in Bezier3 curve, ArcLength arc, in StopPaint paint)
        {
            int n = math.max(1, (int)math.ceil((paint.To - paint.From) / StopPiece));
            for (int i = 0; i < n; i++)
            {
                float a = math.lerp(paint.From, paint.To, i / (float)n), b = math.lerp(paint.From, paint.To, (i + 1) / (float)n);
                float sa = StopShape?.PathShift(paint.Strip, a) ?? 0f, sb = StopShape?.PathShift(paint.Strip, b) ?? 0f;
                AddQuadUp(MarkingSubMesh, OnRoad(StopPoint(curve, arc, a, paint.Left + sa)), OnRoad(StopPoint(curve, arc, a, paint.Right + sa)),
                    OnRoad(StopPoint(curve, arc, b, paint.Right + sb)), OnRoad(StopPoint(curve, arc, b, paint.Left + sb)));
            }
        }

        static int StopSubMesh(StopPaving paving) => paving switch
        {
            StopPaving.Kerb => ConcreteSubMesh,
            StopPaving.Road => PaversSubMesh,
            StopPaving.Tactile => YellowMarkingSubMesh,
            _ => PavementSubMesh,
        };

        void AddStopBlock(in Bezier3 curve, ArcLength arc, in StopBlock block)
        {
            if (block.To - block.From < 0.01f || block.Right - block.Left < 0.01f) return;
            int subMesh = StopSubMesh(block.Paving);
            int n = math.max(1, (int)math.ceil((block.To - block.From) / StopPiece));
            for (int i = 0; i < n; i++)
            {
                float a = math.lerp(block.From, block.To, i / (float)n), b = math.lerp(block.From, block.To, (i + 1) / (float)n);
                float3 la = StopPoint(curve, arc, a, block.Left), ra = StopPoint(curve, arc, a, block.Right);
                float3 lb = StopPoint(curve, arc, b, block.Left), rb = StopPoint(curve, arc, b, block.Right);
                float ta = block.TopAt(a), tb = block.TopAt(b);
                AddQuadUp(subMesh, la + Up(AsphaltY + ta), ra + Up(AsphaltY + ta), rb + Up(AsphaltY + tb), lb + Up(AsphaltY + tb));
                AddStopSide(subMesh, la, lb, la - ra, block.Bottom, ta, tb);
                AddStopSide(subMesh, ra, rb, ra - la, block.Bottom, ta, tb);
                if (i == 0) AddStopSide(subMesh, la, ra, la - lb, block.Bottom, ta, ta);
                if (i == n - 1) AddStopSide(subMesh, lb, rb, lb - la, block.Bottom, tb, tb);
            }
        }

        /// <summary>An upright side from <paramref name="a"/> to <paramref name="b"/>, facing <paramref name="facing"/>, from the bottom up to the top's height at each end (over the road).</summary>
        void AddStopSide(int subMesh, float3 a, float3 b, float3 facing, float bottom, float topA, float topB)
        {
            if (topA - bottom < 0.002f && topB - bottom < 0.002f) return;
            float3 normal = math.normalizesafe(new float3(facing.x, 0f, facing.z));
            float3 a0 = a + Up(AsphaltY + bottom), a1 = a + Up(AsphaltY + topA), b0 = b + Up(AsphaltY + bottom), b1 = b + Up(AsphaltY + topB);
            // Unity's front faces wind clockwise, which makes cross(p1-p0, p2-p0) the outward normal.
            if (math.dot(math.cross(b0 - a0, new float3(0f, 1f, 0f)), normal) < 0f)
            {
                (a0, b0) = (b0, a0);
                (a1, b1) = (b1, a1);
            }

            AddTriangle(subMesh, a0, b0, a1, normal);
            AddTriangle(subMesh, a1, b0, b1, normal);
        }
    }
}
