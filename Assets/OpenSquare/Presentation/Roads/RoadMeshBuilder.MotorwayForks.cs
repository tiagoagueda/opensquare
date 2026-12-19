using System.Collections.Generic;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A motorway or trunk road's diverge or merge drawn as a piece of its own (#1250, <see cref="MotorwayForkPiece"/>):
    /// beside the main carriageway's edge, the auxiliary lane (tapering in, then full width), then the painted gore with
    /// chevrons opening between the main and the slip road, to the nose. The carriageways run through the node with
    /// their own meshes and lane lines; the node gets no plate (<see cref="MotorwayForkDrawing"/>).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>One cross-section of a fork piece, from the node out along the main carriageway.</summary>
        public struct ForkPieceStation
        {
            /// <summary>The main carriageway's edge on the slip road's side (its driving lanes' edge), as its mesh is drawn: on the ground (y 0) or at the deck's height.</summary>
            public float3 Edge;

            /// <summary>Unit direction across the main, towards the slip road.</summary>
            public float3 Out;

            /// <summary>The gore's width between the main's edge and the auxiliary lane, metres.</summary>
            public float Gap;

            /// <summary>The auxiliary lane's width, metres.</summary>
            public float Width;
        }

        /// <summary>How far the auxiliary lane's surface reaches over the main's edge, metres: over its edge line, so the lane line between them is the dashed one drawn here.</summary>
        const float ForkPieceOverlap = 0.15f;

        /// <summary>
        /// The piece along its stations (two at least, from the node out): the auxiliary lane's surface in the main's
        /// surface (<paramref name="surfaceSubMesh"/>) with its outer edge line and the dashed line between it and the
        /// main, the gore's surface with its edge line and chevrons; on a deck (<paramref name="deck"/>, stations at the
        /// deck's height), the deck under it and its outer side. <paramref name="joint"/>, when given (four points: the
        /// stem's end and the main's, each from its left to its right looking away from the node), fills the sliver
        /// between the two carriageways' square ends at the node.
        /// </summary>
        public void AddMotorwayForkPiece(IReadOnlyList<ForkPieceStation> stations, bool deck, int surfaceSubMesh, IReadOnlyList<float3> joint = null)
        {
            int n = stations?.Count ?? 0;
            if (n < 2) return;
            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                PatternAlong(stations[n - 1].Edge - stations[0].Edge);
                if (joint != null && joint.Count == 4)
                {
                    // The stem's left meets the main's right: around the sliver, stem left, stem right, main left, main right.
                    AddQuadUp(surfaceSubMesh, PieceLevel(joint[0]) + Up(AsphaltY), PieceLevel(joint[1]) + Up(AsphaltY), PieceLevel(joint[2]) + Up(AsphaltY), PieceLevel(joint[3]) + Up(AsphaltY));
                }

                float sinceChevron = ChevronSpacing * 0.5f, dashed = 0f;
                for (int i = 1; i < n; i++)
                {
                    ForkPieceStation a = stations[i - 1], b = stations[i];
                    float3 ea = PieceLevel(a.Edge), eb = PieceLevel(b.Edge);
                    float3 ia = ea + a.Out * a.Gap, ib = eb + b.Out * b.Gap;
                    float3 oa = ia + a.Out * a.Width, ob = ib + b.Out * b.Width;
                    bool lane = a.Width > 0.01f || b.Width > 0.01f;
                    bool gore = a.Gap > 0.01f || b.Gap > 0.01f;
                    if (lane)
                    {
                        // Over the main's edge line where the lane runs beside it, so the line between them is the dashed one.
                        float3 ca = a.Gap > 0.01f ? ia : ia - a.Out * ForkPieceOverlap, cb = b.Gap > 0.01f ? ib : ib - b.Out * ForkPieceOverlap;
                        AddQuadUp(surfaceSubMesh, ca + Up(AsphaltY), oa + Up(AsphaltY), ob + Up(AsphaltY), cb + Up(AsphaltY));
                        AddMarkingLine(oa, ob);
                    }

                    if (gore)
                    {
                        AddQuadUp(surfaceSubMesh, ea + Up(AsphaltY), ia + Up(AsphaltY), ib + Up(AsphaltY), eb + Up(AsphaltY));
                        AddMarkingLine(ea, eb);
                        AddMarkingLine(ia, ib);
                        sinceChevron += math.distance((ea + ia).xz * 0.5f, (eb + ib).xz * 0.5f);
                        float width = math.distance(eb.xz, ib.xz);
                        if (sinceChevron >= ChevronSpacing && width > 0.6f)
                        {
                            // A chevron pointing back to the node: from each edge out to the middle further on.
                            sinceChevron = 0f;
                            float3 middle = (eb + ib) * 0.5f;
                            AddMarkingLine(math.lerp(ea, eb, 0.2f), middle, MarkingHalfWidth * 2f);
                            AddMarkingLine(math.lerp(ia, ib, 0.2f), middle, MarkingHalfWidth * 2f);
                        }
                    }
                    else if (lane)
                    {
                        // The lane line between the main and the auxiliary lane, dashed as a segment's.
                        float length = math.distance(ea.xz, eb.xz);
                        float from = dashed, to = dashed + length;
                        float period = DashLength + DashGap;
                        for (float start = math.floor(from / period) * period; start < to; start += period)
                        {
                            float d0 = math.max(start, from), d1 = math.min(start + DashLength, to);
                            if (d1 - d0 < 0.05f || length < 1e-4f) continue;
                            AddMarkingLine(math.lerp(ea, eb, (d0 - from) / length), math.lerp(ea, eb, (d1 - from) / length));
                        }

                        dashed = to;
                    }

                    if (deck && (lane || gore))
                    {
                        // The deck under the lane and the gore, and its outer side.
                        float3 down = Up(-RoadEngineering.DeckDepth);
                        AddTriangleDown(PavementSubMesh, ea + down, oa + down, ob + down);
                        AddTriangleDown(PavementSubMesh, ea + down, ob + down, eb + down);
                        AddWall(oa, ob, a.Out, -RoadEngineering.DeckDepth, AsphaltY);
                    }
                }

                // The nose: across the gore where the slip road goes its own way.
                ForkPieceStation last = stations[n - 1];
                if (last.Gap > 0.01f)
                {
                    float3 e = PieceLevel(last.Edge);
                    AddMarkingLine(e, e + last.Out * last.Gap);
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>A point as the piece lays it: at its own height on a deck, else on the ground.</summary>
        float3 PieceLevel(float3 p) => m_OnDeck ? p : Flat(p);
    }
}
