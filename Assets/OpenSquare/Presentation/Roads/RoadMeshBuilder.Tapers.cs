using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A lane gained or dropped along an imported motorway or trunk road, drawn
    /// as a taper (#1251, <see cref="LaneTaper"/>): over the last stretch of the
    /// wider piece before the node its strips move to where the other piece has
    /// them and the lane that ends runs out to nothing, so the two pieces meet
    /// strip for strip with no plate and no step. The lane line beside the lane
    /// that ends stops where the taper starts; the edge line beyond it runs out
    /// along the taper to the lane that goes on.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>One end of the segment being drawn that tapers: which end, the plan, and its length fitted to the piece, metres.</summary>
        public struct TaperEnd
        {
            public bool AtStart;
            public LaneTaper Plan;
            public float Length;
        }

        /// <summary>The tapers of the segment being drawn (none, or one per end); set and cleared by the caller.</summary>
        public readonly List<TaperEnd> Tapers = new List<TaperEnd>();

        /// <summary>Strip <paramref name="k"/>'s edges at <paramref name="t"/> along a segment drawn <paramref name="length"/> metres long, its tapers applied.</summary>
        float2 TaperedEdges(int k, float2 own, float t, float length)
        {
            float2 e = own;
            for (int i = 0; i < Tapers.Count; i++)
            {
                TaperEnd taper = Tapers[i];
                if (taper.Plan?.Target == null || k >= taper.Plan.Target.Length) continue;
                float fromEnd = (taper.AtStart ? t : 1f - t) * length;
                if (fromEnd >= taper.Length && (taper.Plan.From == null || fromEnd > taper.Length + 0.01f)) continue;
                e = taper.Plan.At(k, e, fromEnd, taper.Length);
            }

            return e;
        }

        /// <summary>
        /// As <see cref="AddLaneLines"/>, along a segment with tapers: every line follows the edge it is drawn on as
        /// the taper moves it, and a line beside a lane that ends (<see cref="LaneTaper.LineEnds"/>) stops where the taper starts.
        /// </summary>
        void AddTaperedLaneLines(in Bezier3 centre, float length, CrossSection section, float2[] edges)
        {
            RoadMarkingStyle style = MarkingStyle ?? CurrentStyle();
            int lanes = section.Lanes.Count;
            m_Facts.Clear();
            float carriageway = 0f;
            for (int k = 0; k < lanes; k++)
            {
                LaneSpec lane = section.Lanes[k];
                m_Facts.Add(new LaneFacts(lane.Type, lane.Direction, lane.Surface, lane.Change));
                if (lane.Type == LaneType.Driving || lane.Type == LaneType.Bus) carriageway += lane.Width;
            }

            for (int k = 1; k < lanes; k++)
            {
                m_Strokes.Clear();
                RoadLineRules.Between(style, section.Class, section.SpeedLimit, carriageway, m_Facts, k, m_Strokes, section.CentreLine);
                LineSpan(k, length, out float t0, out float t1);
                AddTaperedStrokes(centre, length, k, edges[k], false, t0, t1, m_Strokes);
            }

            if (lanes > 0)
            {
                m_Strokes.Clear();
                RoadLineRules.OuterEdge(style, section.Class, section.SpeedLimit, m_Facts[0], right: false, m_Strokes);
                AddTaperedStrokes(centre, length, 0, edges[0], false, 0f, 1f, m_Strokes);
                m_Strokes.Clear();
                RoadLineRules.OuterEdge(style, section.Class, section.SpeedLimit, m_Facts[lanes - 1], right: true, m_Strokes);
                AddTaperedStrokes(centre, length, lanes - 1, edges[lanes - 1], true, 0f, 1f, m_Strokes);
            }
        }

        /// <summary>On an imported motorway (<see cref="Ribbon"/>) the line of a lane that ends goes on until this share of the taper is left, where the lane has grown too narrow to use.</summary>
        const float LineGoesOn = 0.6f;

        /// <summary>The stretch of the segment (as t) the line between strips k - 1 and k is drawn along: short of each taper it stops at.</summary>
        void LineSpan(int k, float length, out float t0, out float t1)
        {
            t0 = 0f;
            t1 = 1f;
            float l = math.max(length, 1e-3f) / (Ribbon != null ? LineGoesOn : 1f);
            foreach (TaperEnd taper in Tapers)
            {
                if (taper.Plan?.From != null && taper.Plan.BetweenLanes(k))
                {
                    WideEnough(taper, k, length, ref t0, ref t1);
                    continue;
                }

                if (taper.Plan == null || taper.Plan.From != null || !taper.Plan.LineEnds(k)) continue;
                if (taper.AtStart) t0 = math.max(t0, taper.Length / l);
                else t1 = math.min(t1, 1f - taper.Length / l);
            }
        }

        /// <summary>Along a taper that is part of a longer one, a lane line is drawn where the lanes on both its sides are wide enough to have one.</summary>
        static void WideEnough(in TaperEnd taper, int k, float length, ref float t0, ref float t1)
        {
            for (int strip = k - 1; strip <= k; strip++)
            {
                float a = taper.Plan.Target[strip].y - taper.Plan.Target[strip].x, b = taper.Plan.From[strip].y - taper.Plan.From[strip].x;
                if (a >= LaneTaper.LineLeast && b >= LaneTaper.LineLeast) continue;
                // As shares of the piece from the taper's end: it is wide enough before or past this one.
                float at = math.abs(b - a) < 1e-4f ? 2f : (LaneTaper.LineLeast - a) / (b - a) * taper.Length / math.max(length, 1e-3f);
                bool pastIt = b > a;
                if (at > 1f || at < 0f)
                {
                    if (math.max(a, b) >= LaneTaper.LineLeast) continue;
                    t1 = t0;
                    return;
                }

                if (pastIt == taper.AtStart) t0 = math.max(t0, taper.AtStart ? at : 1f - at);
                else t1 = math.min(t1, taper.AtStart ? at : 1f - at);
            }
        }

        /// <summary>Strokes along strip <paramref name="k"/>'s left edge (or its right, <paramref name="right"/>) as the tapers move it, from t0 to t1.</summary>
        void AddTaperedStrokes(in Bezier3 centre, float length, int k, float2 own, bool right, float t0, float t1, List<MarkingStroke> strokes)
        {
            if (t1 - t0 <= 1e-4f) return;
            foreach (MarkingStroke stroke in strokes)
            {
                int subMesh = PaintSubMesh(stroke.Colour);
                if (!stroke.Dashed)
                {
                    int steps = math.max(1, (int)math.ceil(length * (t1 - t0) / 3f));
                    for (int i = 0; i < steps; i++)
                    {
                        float a = math.lerp(t0, t1, i / (float)steps), b = math.lerp(t0, t1, (i + 1) / (float)steps);
                        if (InDeckGap(a, b)) continue;
                        AddTaperedPaint(centre, a, b, Edge(k, own, right, a, length) + stroke.Offset, Edge(k, own, right, b, length) + stroke.Offset, subMesh);
                    }

                    continue;
                }

                m_Spans.Clear();
                RoadLineRules.Dashes(length, stroke.Dash, stroke.Gap, m_Spans);
                foreach ((float from, float to) in m_Spans)
                {
                    float a = math.max(from / length, t0), b = math.min(to / length, t1);
                    if (b - a <= 1e-4f || InDeckGap(a, b)) continue;
                    AddTaperedPaint(centre, a, b, Edge(k, own, right, a, length) + stroke.Offset, Edge(k, own, right, b, length) + stroke.Offset, subMesh);
                }
            }
        }

        float Edge(int k, float2 own, bool right, float t, float length)
        {
            float2 e = TaperedEdges(k, own, t, length);
            return right ? e.y : e.x;
        }

        /// <summary>A piece of paint from t0 to t1, its middle <paramref name="offset0"/> to the right of the centre line at t0 and <paramref name="offset1"/> at t1.</summary>
        void AddTaperedPaint(in Bezier3 centre, float t0, float t1, float offset0, float offset1, int subMesh)
        {
            float3 p0 = OnRoad(centre.Position(t0) + centre.Right(t0) * offset0);
            float3 p1 = OnRoad(centre.Position(t1) + centre.Right(t1) * offset1);
            float3 d = p1 - p0;
            d.y = 0f;
            if (math.lengthsq(d) < 1e-8f) return;
            // Square to the paint's own line, so a line running out across the taper keeps its width.
            float3 r = Bezier3.RightOf(math.normalize(d)) * MarkingHalfWidth;
            AddQuadUp(subMesh, p0 - r, p0 + r, p1 + r, p1 - r);
        }
    }
}
