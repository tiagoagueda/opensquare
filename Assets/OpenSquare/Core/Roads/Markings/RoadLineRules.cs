using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>One painted stroke along a road: where it lies, how it is broken and what colour it is.</summary>
    public readonly struct MarkingStroke
    {
        /// <summary>Metres to the right of the line's place (a boundary between two strips, or a strip's edge).</summary>
        public readonly float Offset;

        public readonly bool Dashed;
        public readonly MarkingColour Colour;

        /// <summary>Dash and gap, metres; only for dashed strokes.</summary>
        public readonly float Dash, Gap;

        public MarkingStroke(float offset, bool dashed, MarkingColour colour, float dash = 0f, float gap = 0f)
        {
            Offset = offset;
            Dashed = dashed;
            Colour = colour;
            Dash = dash;
            Gap = gap;
        }
    }

    /// <summary>What the line rules need to know of one strip of a cross-section.</summary>
    public readonly struct LaneFacts
    {
        public readonly LaneType Type;
        public readonly LaneDirection Direction;
        public readonly Surface Surface;
        public readonly LaneChangeBan Change;

        public LaneFacts(LaneType type, LaneDirection direction, Surface surface, LaneChangeBan change = LaneChangeBan.None)
        {
            Type = type;
            Direction = direction;
            Surface = surface;
            Change = change;
        }

        /// <summary>Cars, buses and the like drive along it: a lane lines are drawn for.</summary>
        public bool IsRoadLane => Type == LaneType.Driving || Type == LaneType.Bus;
    }

    /// <summary>
    /// Which lines a road gets (issue #1139), from its strips, its class and its limit, in a region's
    /// style: a continuous or double centre line between opposing traffic, dashes only between lanes
    /// going the same way, a solid and a dashed line at a shared turn lane, edge lines against
    /// shoulders, parking, buffers and bike lanes, and no paint on gravel and earth. Pure.
    /// </summary>
    public static class RoadLineRules
    {
        /// <summary>How far an edge line lies inside the traffic lane, metres.</summary>
        public const float EdgeInset = 0.15f;

        /// <summary>Whether paint stays on this surface: not on gravel, earth, grass or ballast.</summary>
        public static bool IsPaintable(Surface surface) =>
            surface != Surface.Gravel && surface != Surface.Dirt && surface != Surface.Grass && surface != Surface.Ballast;

        /// <summary>Whether two strips go opposite ways.</summary>
        public static bool Opposed(LaneDirection a, LaneDirection b) =>
            (a == LaneDirection.Forward && b == LaneDirection.Backward) || (a == LaneDirection.Backward && b == LaneDirection.Forward);

        /// <summary>
        /// The strokes of the line between strip <paramref name="k"/> - 1 and strip <paramref name="k"/>
        /// (offsets from the boundary), added to <paramref name="into"/>; none for most pairs.
        /// <paramref name="carriageway"/> is the width of all the traffic lanes together; <paramref name="centre"/>
        /// is the centre line the player chose for the road (#1139), <see cref="CentreLineChoice.Auto"/> for the rules', and
        /// <paramref name="edge"/> its edge lines (#1406).
        /// </summary>
        public static void Between(RoadMarkingStyle style, RoadClass roadClass, float speedLimit, float carriageway,
            IReadOnlyList<LaneFacts> lanes, int k, List<MarkingStroke> into, CentreLineChoice centre = CentreLineChoice.Auto,
            EdgeLineChoice edge = EdgeLineChoice.Auto)
        {
            LaneFacts a = lanes[k - 1], b = lanes[k];
            if (a.Type.IsTrack() || b.Type.IsTrack()) return;
            if (roadClass == RoadClass.Footway) return;

            if (a.IsRoadLane && b.IsRoadLane)
            {
                if (!IsPaintable(a.Surface) || !IsPaintable(b.Surface)) return;
                if (Opposed(a.Direction, b.Direction))
                {
                    if (centre == CentreLineChoice.Auto) CentreLine(style, roadClass, speedLimit, carriageway, lanes, into);
                    else ChosenCentreLine(style, speedLimit, centre, b.Direction == LaneDirection.Forward, into);
                    return;
                }

                style.Dash(speedLimit, out float dash, out float gap);
                ChangeBans(a, b, out bool fromLeft, out bool fromRight);
                if (!style.SolidWhereChangeBanned || (!fromLeft && !fromRight))
                {
                    into.Add(new MarkingStroke(0f, true, style.LaneColour, dash, gap));
                }
                else if (fromLeft && fromRight)
                {
                    into.Add(new MarkingStroke(0f, false, style.LaneColour));
                }
                else
                {
                    // Banned one way only (#1406): the continuous stroke on the side that may not cross, the broken one beside it.
                    float side = style.DoubleLineSpacing * (fromLeft ? -0.5f : 0.5f);
                    into.Add(new MarkingStroke(side, false, style.LaneColour));
                    into.Add(new MarkingStroke(-side, true, style.LaneColour, dash, gap));
                }

                return;
            }

            // A shared turn lane: a solid line on the side of the lane beside it, a dashed one on its own side.
            bool aTurn = a.Type == LaneType.SharedLeftTurn, bTurn = b.Type == LaneType.SharedLeftTurn;
            if ((aTurn && b.IsRoadLane) || (bTurn && a.IsRoadLane))
            {
                LaneFacts road = aTurn ? b : a;
                if (!IsPaintable(road.Surface)) return;
                style.Dash(speedLimit, out float dash, out float gap);
                if (!style.CompoundTurnLaneLines)
                {
                    into.Add(new MarkingStroke(0f, true, style.CentreColour, dash, gap));
                    return;
                }

                float half = style.DoubleLineSpacing * 0.5f;
                // The solid stroke lies on the road lane's side, the dashed on the turn lane's.
                float solidAt = aTurn ? half : -half;
                into.Add(new MarkingStroke(solidAt, false, style.CentreColour));
                into.Add(new MarkingStroke(-solidAt, true, style.CentreColour, dash, gap));
                return;
            }

            // Bike lanes beside a traffic lane, and between two bike lanes.
            if ((a.Type == LaneType.Biking && b.IsRoadLane) || (b.Type == LaneType.Biking && a.IsRoadLane))
            {
                LaneFacts road = a.IsRoadLane ? a : b;
                if (!IsPaintable(road.Surface) || style.BikeEdge == EdgeLineKind.None) return;
                style.Dash(speedLimit, out float dash, out float gap);
                into.Add(Stroke(style.BikeEdge, style, 0f, dash, gap));
                return;
            }

            // Edge lines where a traffic lane meets a shoulder, parking or a painted buffer.
            if (a.IsRoadLane) Edge(style, speedLimit, a, b.Type, towardsRight: true, into, edge);
            else if (b.IsRoadLane) Edge(style, speedLimit, b, a.Type, towardsRight: false, into, edge);
        }

        /// <summary>
        /// The edge line along the outer side of a traffic lane at the edge of a road with no
        /// kerb (rural, trunk, motorway): none against paving, gravel or earth.
        /// <paramref name="right"/> is the road's right edge. Offsets are from the strip's edge.
        /// </summary>
        public static void OuterEdge(RoadMarkingStyle style, RoadClass roadClass, float speedLimit, LaneFacts lane, bool right, List<MarkingStroke> into,
            EdgeLineChoice edge = EdgeLineChoice.Auto)
        {
            if (!lane.IsRoadLane || !IsPaintable(lane.Surface) || roadClass == RoadClass.Footway) return;
            bool open = roadClass == RoadClass.Rural || roadClass == RoadClass.Trunk || roadClass == RoadClass.Motorway;
            EdgeLineKind kind = EdgeLineChoices.Kind(edge, style.OuterEdgeLines && open ? EdgeLineKind.Solid : EdgeLineKind.None);
            if (kind == EdgeLineKind.None) return;
            style.Dash(speedLimit, out float dash, out float gap);
            into.Add(Stroke(kind, style, right ? -EdgeInset : EdgeInset, dash, gap));
        }

        static void Edge(RoadMarkingStyle style, float speedLimit, LaneFacts road, LaneType other, bool towardsRight, List<MarkingStroke> into, EdgeLineChoice edge)
        {
            if (!IsPaintable(road.Surface)) return;
            EdgeLineKind kind = other switch
            {
                LaneType.Parking => style.ParkingEdge,
                LaneType.Shoulder => style.ShoulderEdge,
                LaneType.Buffer => style.BufferEdge,
                _ => EdgeLineKind.None,
            };
            kind = EdgeLineChoices.Kind(edge, kind); // the player's, beside a kerb too (#1406)
            if (kind == EdgeLineKind.None) return;
            // Inside the traffic lane: left of the boundary when the lane is on its left.
            float offset = towardsRight ? -EdgeInset : EdgeInset;
            style.Dash(speedLimit, out float dash, out float gap);
            into.Add(Stroke(kind, style, offset, dash, gap));
        }

        static MarkingStroke Stroke(EdgeLineKind kind, RoadMarkingStyle style, float offset, float dash, float gap) =>
            kind == EdgeLineKind.Dashed
                ? new MarkingStroke(offset, true, style.LaneColour, dash, gap)
                : new MarkingStroke(offset, false, style.LaneColour);

        static void CentreLine(RoadMarkingStyle style, RoadClass roadClass, float speedLimit, float carriageway,
            IReadOnlyList<LaneFacts> lanes, List<MarkingStroke> into)
        {
            int forward = 0, backward = 0;
            foreach (LaneFacts lane in lanes)
            {
                if (!lane.IsRoadLane) continue;
                if (lane.Direction == LaneDirection.Forward) forward++;
                else if (lane.Direction == LaneDirection.Backward) backward++;
            }

            if (forward >= 2 || backward >= 2)
            {
                // Two or more lanes each way: a double solid line.
                float half = style.DoubleLineSpacing * 0.5f;
                into.Add(new MarkingStroke(-half, false, style.CentreColour));
                into.Add(new MarkingStroke(half, false, style.CentreColour));
                return;
            }

            // Two lanes: a narrow local street has none, a fast road or a motorway a solid line, the rest dashes.
            if (roadClass == RoadClass.Local && carriageway < style.CentreLineFromWidth) return;
            if (roadClass == RoadClass.Motorway || speedLimit >= style.FastFrom)
            {
                into.Add(new MarkingStroke(0f, false, style.CentreColour));
                return;
            }

            style.Dash(speedLimit, out float dash, out float gap);
            into.Add(new MarkingStroke(0f, true, style.CentreColour, dash, gap));
        }

        /// <summary>
        /// The centre line the player chose (#1139), in the region's colour and dashes. <paramref name="forwardOnRight"/>
        /// is whether the lanes right of the line run the way the road was drawn: a one-sided line has its broken stroke
        /// on the side of the traffic that may overtake, since a driver may cross only a broken stroke nearest to them.
        /// </summary>
        public static void ChosenCentreLine(RoadMarkingStyle style, float speedLimit, CentreLineChoice choice, bool forwardOnRight, List<MarkingStroke> into)
        {
            style.Dash(speedLimit, out float dash, out float gap);
            float half = style.DoubleLineSpacing * 0.5f;
            switch (choice)
            {
                case CentreLineChoice.Dashed:
                    into.Add(new MarkingStroke(0f, true, style.CentreColour, dash, gap));
                    break;
                case CentreLineChoice.Solid:
                    into.Add(new MarkingStroke(0f, false, style.CentreColour));
                    break;
                case CentreLineChoice.DoubleSolid:
                    into.Add(new MarkingStroke(-half, false, style.CentreColour));
                    into.Add(new MarkingStroke(half, false, style.CentreColour));
                    break;
                case CentreLineChoice.OvertakeForward:
                case CentreLineChoice.OvertakeBackward:
                    bool passOnRight = (choice == CentreLineChoice.OvertakeForward) == forwardOnRight;
                    float broken = passOnRight ? half : -half;
                    into.Add(new MarkingStroke(broken, true, style.CentreColour, dash, gap));
                    into.Add(new MarkingStroke(-broken, false, style.CentreColour));
                    break;
            }
        }

        /// <summary>
        /// Whether a lane change between two neighbouring lanes going the same way is banned
        /// (sides as the drivers see them: a forward driver's right is towards the higher strip).
        /// </summary>
        public static bool ChangeBanned(LaneFacts a, LaneFacts b)
        {
            ChangeBans(a, b, out bool fromLeft, out bool fromRight);
            return fromLeft || fromRight;
        }

        /// <summary>
        /// Which way a change between two neighbouring lanes going the same way is banned (#1406): <paramref name="fromLeft"/>
        /// from the lower strip into the higher, <paramref name="fromRight"/> back, as they lie in the cross-section.
        /// </summary>
        public static void ChangeBans(LaneFacts a, LaneFacts b, out bool fromLeft, out bool fromRight)
        {
            // Looking the other way, a driver's left is towards the higher strip.
            bool backward = a.Direction == LaneDirection.Backward;
            fromLeft = (a.Change & (backward ? LaneChangeBan.Left : LaneChangeBan.Right)) != 0;
            fromRight = (b.Change & (backward ? LaneChangeBan.Right : LaneChangeBan.Left)) != 0;
        }

        /// <summary>
        /// Where the dashes of a line of this length lie: a whole number of dashes, stretched or
        /// squeezed a little to fit, with half a gap at each end, so the line runs on evenly where
        /// two segments of one road meet (#837). Distances along the line, metres; empty when the line is too short.
        /// </summary>
        public static void Dashes(float length, float dash, float gap, List<(float from, float to)> into)
        {
            float period = dash + gap;
            if (period <= 0f || length < period * 0.5f) return;
            int count = System.Math.Max(1, (int)System.Math.Round(length / period));
            float fit = length / (count * period);
            for (int n = 0; n < count; n++)
            {
                float d = (n * period + gap * 0.5f) * fit;
                into.Add((d, d + dash * fit));
            }
        }
    }
}
