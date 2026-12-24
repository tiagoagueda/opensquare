using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// What a region paints on its lanes besides lines (issue #1406): bus, tram and cycle lanes laid in its colours
    /// with their word or picture, and the lines and marks of kerbside parking bays. Stretches the player coloured
    /// or left bare (<see cref="TintSpans"/>) are drawn here too, so the lines and arrows stay on top of them.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>Red, green and blue lanes, after the tube's glass (13).</summary>
        public const int RedLaneSubMesh = 14, GreenLaneSubMesh = 15, BlueLaneSubMesh = 16;

        /// <summary>A coloured lane lies this far above its surface, metres: under the lines (<see cref="RoadSurfaceOrder.MarkingLift"/>).</summary>
        const float TintLift = RoadSurfaceOrder.MarkingLift * 0.5f;

        /// <summary>Between two words or pictures along a lane, and the shortest lane that gets a word (clear of its arrow) and a picture, metres.</summary>
        const float SymbolEvery = 60f, WordFrom = 40f, SymbolFrom = 12f;

        /// <summary>A stretch of a strip the player coloured, or left bare: from and to along the segment's trimmed curve (0 to 1).</summary>
        public readonly struct TintSpan
        {
            public readonly int Strip;
            public readonly float From, To;
            public readonly LaneTint Tint;

            public TintSpan(int strip, float from, float to, LaneTint tint)
            {
                Strip = strip;
                From = from;
                To = to;
                Tint = tint;
            }
        }

        /// <summary>The player's stretches of the next segment added, the later over the earlier; the caller fills and clears them as <see cref="Pockets"/>.</summary>
        public readonly List<TintSpan> TintSpans = new List<TintSpan>();

        readonly List<float> m_TintCuts = new List<float>();
        readonly List<BayLine> m_BayLines = new List<BayLine>();
        readonly List<BayMark> m_BayMarks = new List<BayMark>();

        static int TintSubMesh(LaneTint tint) => tint switch
        {
            LaneTint.Green => GreenLaneSubMesh,
            LaneTint.Blue => BlueLaneSubMesh,
            LaneTint.Yellow => YellowMarkingSubMesh,
            _ => RedLaneSubMesh,
        };

        /// <summary>The colour of a strip at <paramref name="t"/>, and whether the player chose it.</summary>
        LaneTint TintAt(RoadMarkingStyle style, LaneType type, int strip, float t, out bool chosen)
        {
            chosen = false;
            LaneTint tint = style.TintOf(type);
            foreach (TintSpan span in TintSpans)
            {
                if (span.Strip != strip || t < span.From || t > span.To) continue;
                tint = span.Tint;
                chosen = true;
            }

            return tint;
        }

        /// <summary>Whether a strip can be coloured: one something drives or rides along, on a paved surface, that is not a railway.</summary>
        static bool CanTint(in LaneSpec lane) => lane.Type.IsForMovingVehicles() && lane.Type != LaneType.Rail && RoadLineRules.IsPaintable(lane.Surface);

        void AddLanePaint(in Bezier3 centre, float length, CrossSection section, float2[] edges, bool[] raised)
        {
            if (section.Network != TrackNetwork.Road || length < 1f) return;
            RoadMarkingStyle style = MarkingStyle ?? CurrentStyle();
            for (int k = 0; k < edges.Length; k++)
            {
                LaneSpec lane = section.Lanes[k];
                if (CanTint(lane))
                {
                    AddTint(style, centre, length, lane.Type, k, edges[k], raised[k] ? PavementY : AsphaltY);
                    if (style.LaneSymbols) AddLaneSymbols(style, centre, length, lane, k, edges[k], raised[k] ? PavementY : AsphaltY);
                }
                else if (lane.Type == LaneType.Parking && style.BayLines && !raised[k] && RoadLineRules.IsPaintable(lane.Surface))
                {
                    AddBays(style, centre, length, section, k, edges[k]);
                }
            }

            m_LineOf = 0;
            m_Follow = Follow.Nothing;
        }

        /// <summary>A strip's colour, in slices that follow the bend, cut where the player's stretches start and end.</summary>
        void AddTint(RoadMarkingStyle style, in Bezier3 centre, float length, LaneType type, int k, float2 edge, float y)
        {
            bool any = style.TintOf(type) != LaneTint.None;
            foreach (TintSpan span in TintSpans) any |= span.Strip == k;
            if (!any) return;
            m_TintCuts.Clear();
            int steps = math.max(1, (int)math.ceil(length / 3f));
            for (int i = 0; i <= steps; i++) m_TintCuts.Add(i / (float)steps);
            foreach (TintSpan span in TintSpans)
            {
                if (span.Strip != k) continue;
                if (span.From > 0f && span.From < 1f) m_TintCuts.Add(span.From);
                if (span.To > 0f && span.To < 1f) m_TintCuts.Add(span.To);
            }

            m_TintCuts.Sort();
            for (int i = 1; i < m_TintCuts.Count; i++)
            {
                float t0 = m_TintCuts[i - 1], t1 = m_TintCuts[i], t = (t0 + t1) * 0.5f;
                if ((t1 - t0) * length < 0.01f) continue;
                LaneTint tint = TintAt(style, type, k, t, out bool _);
                if (tint == LaneTint.None || InDeckGap(t0, t1)) continue;
                FollowStrip(k, Follow.LeftEdge); // where a tram stop moves it (#1286)
                float l0 = edge.x + ShiftAt(t0), l1 = edge.x + ShiftAt(t1);
                FollowStrip(k, Follow.RightEdge);
                float r0 = edge.y + ShiftAt(t0), r1 = edge.y + ShiftAt(t1);
                if (r0 - l0 < 0.3f || r1 - l1 < 0.3f) continue; // taken by a stop
                float3 p0 = centre.Position(t0), p1 = centre.Position(t1), across0 = centre.Right(t0), across1 = centre.Right(t1);
                AddQuadUp(TintSubMesh(tint), OnRoad(p0 + across0 * l0, y + TintLift), OnRoad(p0 + across0 * r0, y + TintLift),
                    OnRoad(p1 + across1 * r1, y + TintLift), OnRoad(p1 + across1 * l1, y + TintLift));
            }
        }

        /// <summary>The word of a bus lane and the bicycle of a cycle lane, every so often along it, facing its traffic.</summary>
        void AddLaneSymbols(RoadMarkingStyle style, in Bezier3 centre, float length, in LaneSpec lane, int k, float2 edge, float y)
        {
            bool bus = lane.Type == LaneType.Bus, bike = lane.Type == LaneType.Biking;
            if (!bus && !bike || bus && string.IsNullOrEmpty(style.BusLaneText) || length < (bus ? WordFrom : SymbolFrom)) return;
            float width = edge.y - edge.x;
            m_Shapes.Clear();
            if (bus) RoadLettering.Text(style.BusLaneText, width, 1f, m_Shapes);
            else RoadSymbols.Shapes(RoadSymbols.Bicycle, math.min(1f, width / 1.4f), m_Shapes);

            int count = math.max(1, (int)math.round(length / SymbolEvery));
            for (int i = 0; i < count; i++)
            {
                float t = (i + 0.5f) / count;
                // Where the player left the lane bare, its word goes with its colour.
                if (TintAt(style, lane.Type, k, t, out bool chosen) == LaneTint.None && chosen) continue;
                if (InDeckGap(t, t)) continue;
                FollowStrip(k, Follow.Path);
                AddShapes(centre, t, (edge.x + edge.y) * 0.5f + ShiftAt(t), lane.Direction == LaneDirection.Backward, y, PaintSubMesh(style.LaneColour));
            }
        }

        /// <summary>The shapes in m_Shapes on the road, their middle <paramref name="offset"/> metres right of the centre line at t, turned round for traffic going to the Start.</summary>
        void AddShapes(in Bezier3 centre, float t, float offset, bool backward, float y, int subMesh)
        {
            float3 at = centre.Position(t) + centre.Right(t) * offset, along = centre.Direction(t), across = centre.Right(t);
            if (backward)
            {
                along = -along;
                across = -across;
            }

            AddShapes(at, along, across, y, subMesh);
        }

        void AddShapes(float3 at, float3 along, float3 across, float y, int subMesh)
        {
            along.y = 0f;
            across.y = 0f;
            foreach (ShapePoint[] shape in m_Shapes)
            {
                float3 first = OnRoad(at + across * shape[0].X + along * shape[0].Y, y + RoadSurfaceOrder.MarkingLift);
                for (int i = 2; i < shape.Length; i++)
                {
                    AddTriangleUp(subMesh, first, OnRoad(at + across * shape[i - 1].X + along * shape[i - 1].Y, y + RoadSurfaceOrder.MarkingLift),
                        OnRoad(at + across * shape[i].X + along * shape[i].Y, y + RoadSurfaceOrder.MarkingLift));
                }
            }
        }

        /// <summary>A parking strip's bays: the lines between them and the marks in the ones kept for some, where the parked cars stand (<see cref="KerbBays"/>).</summary>
        void AddBays(RoadMarkingStyle style, in Bezier3 centre, float length, CrossSection section, int k, float2 edge)
        {
            // The kerb is on the side away from the lane the bays open on to.
            bool kerbOnRight = k > 0 && section.Lanes[k - 1].Type.IsForMovingVehicles() || k == section.Lanes.Count - 1;
            if (k + 1 < section.Lanes.Count && section.Lanes[k + 1].Type.IsForMovingVehicles()) kerbOnRight = false;
            bool backward = section.Lanes[k].Direction == LaneDirection.Backward; // the bays are counted the way the lane goes
            float width = edge.y - edge.x;
            KerbParking kerb = section.KerbOf(k);
            m_BayLines.Clear();
            m_BayMarks.Clear();
            BayLines.Plan(kerb, length, width, null, m_BayLines, m_BayMarks);
            FollowStrip(k, Follow.Path);
            int subMesh = PaintSubMesh(style.LaneColour);

            foreach (BayLine line in m_BayLines)
            {
                float t0 = At(line.Along0), t1 = At(line.Along1);
                if (InDeckGap(t0, t1) || !LineShown(k, (t0 + t1) * 0.5f)) continue;
                float3 a = Place(centre, line.Along0, line.Out0), b = Place(centre, line.Along1, line.Out1);
                AddMarkingLine(a, b, MarkingHalfWidth * 0.75f, subMesh);
            }

            foreach (BayMark mark in m_BayMarks)
            {
                float t = At(mark.Along);
                if (InDeckGap(t, t)) continue;
                string symbol = BayLines.Symbol(mark.Use), word = symbol == null ? BayLines.Word(style, mark.Use) : string.Empty;
                m_Shapes.Clear();
                float room = kerb.Layout == ParkingLayout.Parallel ? width : mark.Length;
                if (symbol != null) RoadSymbols.Shapes(symbol, math.min(1f, room / 2.2f), m_Shapes);
                else if (word.Length > 0) RoadLettering.Text(word, room, 0.6f, m_Shapes);
                if (m_Shapes.Count == 0) continue;
                float3 at = Place(centre, mark.Along, mark.Out), along = centre.Direction(t) * (backward ? -1f : 1f), across = centre.Right(t) * (backward ? -1f : 1f);
                if (kerb.Layout != ParkingLayout.Parallel)
                {
                    // Read from the carriageway: forward is towards the kerb.
                    along = centre.Right(t) * (kerbOnRight ? 1f : -1f);
                    across = Bezier3.RightOf(along);
                }

                AddShapes(at, along, across, AsphaltY, subMesh);
            }

            float At(float metres) => math.saturate((backward ? length - metres : metres) / length);

            float3 Place(in Bezier3 curve, float metres, float outwards)
            {
                float t = At(metres);
                float offset = kerbOnRight ? edge.y - outwards : edge.x + outwards;
                return curve.Position(t) + curve.Right(t) * (offset + ShiftAt(t));
            }
        }
    }
}
