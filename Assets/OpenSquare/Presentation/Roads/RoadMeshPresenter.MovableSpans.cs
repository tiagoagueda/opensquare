using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    public sealed partial class RoadMeshPresenter
    {
        readonly List<float2> m_Gaps = new List<float2>();

        /// <summary>Which spans of the segment <see cref="m_Gaps"/> are, by their place in its list.</summary>
        readonly List<int> m_GapSpans = new List<int>();

        readonly RoadMeshBuilder m_LeafBuilder = new RoadMeshBuilder();

        /// <summary>
        /// The deck gaps of a segment (<see cref="m_Gaps"/>, along its trimmed curve): each of its
        /// movable spans that is not shut (<c>MovableBridgeSystem</c>'s site key, <c>road:segment:span</c>),
        /// and a stamp of them, 0 for none.
        /// </summary>
        int GapsOf(EntityManager em, Entity segment, in RoadSegment s)
        {
            m_Gaps.Clear();
            m_GapSpans.Clear();
            if (!MovableOpenings.Any || !s.Vertical.Elevates()) return 0;
            List<RoadBridgeSpan> spans = RoadNetworkEditor.BridgeSpans(em, segment);
            if (spans == null || spans.Count == 0) return 0;
            ulong key = LaneNetworkSystem.SegmentKey(em, segment);
            float t0 = s.StartT, t1 = s.EndT, range = math.max(1e-4f, t1 - t0);
            int stamp = 0;
            for (int k = 0; k < spans.Count; k++)
            {
                if (!spans[k].Type.IsMovable() || !MovableOpenings.IsOpen($"road:{key}:{k}")) continue;
                m_Gaps.Add(new float2(math.saturate((spans[k].T0 - t0) / range), math.saturate((spans[k].T1 - t0) / range)));
                m_GapSpans.Add(k);
                stamp = stamp * 31 + k + 1;
            }

            return stamp;
        }

        /// <summary>
        /// Builds the leaves of a segment's spans that are not shut (<see cref="m_GapSpans"/>) from its own cross-section
        /// (#1765): two for a bascule, meeting in the middle, else one.
        /// </summary>
        void BuildLeaves(EntityManager em, Entity segment, in RoadSegment s, CrossSection section, BridgePath path, IReadOnlyList<BridgeSpan> spans)
        {
            if (m_GapSpans.Count == 0) return;
            MovableOpenings.Materials = m_Materials;
            ulong key = LaneNetworkSystem.SegmentKey(em, segment);
            foreach (int k in m_GapSpans)
            {
                BridgeSpan span = spans[k];
                float middle = (span.From + span.To) * 0.5f;
                var leaves = new List<MovableOpenings.Leaf>(2);
                if (MovableMotion.Has(span.Form))
                {
                    BuildPieces(s, section, path, span, leaves);
                }
                else if (span.Type == BridgeType.Bascule)
                {
                    leaves.Add(BuildLeaf(s, section, path, span, span.From, middle, span.From, -1));
                    leaves.Add(BuildLeaf(s, section, path, span, middle, span.To, span.To, 1));
                }
                else
                {
                    leaves.Add(BuildLeaf(s, section, path, span, span.From, span.To, middle, 0));
                }

                MovableOpenings.SetLeaves($"road:{key}:{k}", leaves);
            }
        }

        /// <summary>A road on a stress ribbon bridge (#1765): piece by piece where its deck hangs, as thin as the band is.</summary>
        void AddHungRoad(in RoadSegment s, CrossSection section, HungDeck hung)
        {
            m_Builder.DeckEdgeDepth = math.min(m_Builder.DeckEdgeDepth, BridgeRules.Current.FormOf(BridgeType.Girder, BridgeForm.StressRibbon).DepthLeast);
            foreach (Bezier3 piece in hung.Lines(s.TrimmedCurve, s.StartT, s.EndT)) m_Builder.AddSegment(piece, math.max(0.1f, piece.Length()), section, deck: true, piers: false);
        }

        readonly List<(float From, float To)> m_PieceEnds = new List<(float From, float To)>();

        /// <summary>The pieces of a span that opens in a way of its own (<see cref="MovableMotion"/>), those that stay where they are too.</summary>
        void BuildPieces(in RoadSegment s, CrossSection section, BridgePath path, in BridgeSpan span, List<MovableOpenings.Leaf> into)
        {
            MovableFrame frame = RoadMeshBuilder.FrameOf(path, span, section.HalfWidth, BridgeRules.Current);
            var axes = new RoadMeshBuilder.SpanAxes(path, span);
            var world = new Matrix4x4(new float4(axes.Right, 0f), new float4(axes.Up, 0f), new float4(axes.Along, 0f), new float4(axes.Origin, 1f));
            MovableMotion.Pieces(frame, m_PieceEnds);
            for (int i = 0; i < m_PieceEnds.Count; i++)
            {
                (float from, float to) = m_PieceEnds[i];
                float t0 = math.clamp(path.TAt(span.From + from), s.StartT, s.EndT), t1 = math.clamp(path.TAt(span.From + to), s.StartT, s.EndT);
                m_LeafBuilder.Clear();
                m_LeafBuilder.DeckEdgeDepth = RoadMeshBuilder.SlabDepth;
                if (t1 > t0) m_LeafBuilder.AddMovablePiece(path, s.Curve.Sub(t0, t1), section, span, i, from, to);
                MovableOpenings.Leaf leaf = Finish(new MovableOpenings.Leaf());
                (leaf.Piece, leaf.Span, leaf.Frame) = (i, frame, world);
                into.Add(leaf);
            }
        }

        /// <summary>Gives a leaf the mesh that was built.</summary>
        MovableOpenings.Leaf Finish(MovableOpenings.Leaf leaf)
        {
            var mesh = new Mesh { name = "Movable span" };
            m_LeafBuilder.ToMesh(mesh);
            leaf.Mesh = mesh;
            for (int m = 0; m < mesh.subMeshCount; m++)
            {
                if (mesh.GetSubMesh(m).indexCount > 0) leaf.SubMeshes.Add(m);
            }

            return leaf;
        }

        MovableOpenings.Leaf BuildLeaf(in RoadSegment s, CrossSection section, BridgePath path, in BridgeSpan span, float from, float to, float hinge, int end)
        {
            float t0 = math.clamp(path.TAt(from), s.StartT, s.EndT), t1 = math.clamp(path.TAt(to), s.StartT, s.EndT);
            m_LeafBuilder.Clear();
            m_LeafBuilder.DeckEdgeDepth = RoadMeshBuilder.SlabDepth;
            if (t1 > t0) m_LeafBuilder.AddMovableLeaf(path, s.Curve.Sub(t0, t1), section, span, from, to);
            float3 at = path.PositionAt(hinge);
            at.y -= BridgeRules.Current.DepthAt(span.Type, span.Length, span.Form) * 0.5f;
            return Finish(new MovableOpenings.Leaf { Hinge = at, End = end });
        }
    }
}
