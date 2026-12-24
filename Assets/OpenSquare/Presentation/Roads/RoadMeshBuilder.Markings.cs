using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Road markings (issues #1139, #1133, #1118): the lines along a road by the region's rules
    /// (<see cref="RoadLineRules"/>), and the paint and kerb ramps at a junction (stop and give-way
    /// lines, lane arrows, zebra crossings). The rules are Unity-free in Core/Roads/Markings; this
    /// only lays them on the road.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>The paint of yellow lines (a region's line between opposing traffic): white is <see cref="MarkingSubMesh"/>.</summary>
        public const int YellowMarkingSubMesh = 10;

        /// <summary>Length of a kerb ramp out into the road, and half its width, metres.</summary>
        const float RampLength = 0.7f, RampHalfWidth = 0.9f;

        /// <summary>The marking style in use; null follows the city's region (<see cref="RoadMarkingStyles.Active"/>).</summary>
        public RoadMarkingStyle MarkingStyle;

        /// <summary>
        /// The centre and edge lines the player chose for a road of the lane network (its index there), for the lines that run
        /// on through a junction (#1406); null when nobody can say. Read from the road itself, not the network, which paint does not rebuild.
        /// </summary>
        public System.Func<int, (CentreLineChoice centre, EdgeLineChoice edge)> LineChoices;

        readonly List<LaneFacts> m_Facts = new List<LaneFacts>();
        readonly List<MarkingStroke> m_Strokes = new List<MarkingStroke>();
        readonly List<(float from, float to)> m_Spans = new List<(float from, float to)>();
        readonly List<ShapePoint[]> m_Shapes = new List<ShapePoint[]>();
        readonly List<float2> m_Crossed = new List<float2>();

        static RoadMarkingStyle CurrentStyle() => RoadMarkingStyles.Active; // the city's region decides, not the player's units (#1406)

        static int PaintSubMesh(MarkingColour colour) => colour == MarkingColour.Yellow ? YellowMarkingSubMesh : MarkingSubMesh;

        /// <summary>A point on the road surface for paint: lifted onto the markings' height, on the deck's own height when on one.</summary>
        float3 OnRoad(float3 p, float y = MarkingY) => m_OnDeck ? p + Up(y) : Flat(p) + Up(y);

        // ------------------------------------------------------------------ lines along a road

        /// <summary>
        /// The lines of one segment: between each pair of neighbouring strips by <see cref="RoadLineRules.Between"/>
        /// (a centre line between opposing traffic, dashes between lanes going the same way, the lines of a shared
        /// turn lane, edge lines), and along the outer lanes of a road with no kerb. None on gravel and earth.
        /// The centre line is the one the player chose in the lane editor, when they chose one (#1139).
        /// </summary>
        void AddLaneLines(in Bezier3 centre, float length, CrossSection section, float2[] edges)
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
                LaneType a = section.Lanes[k - 1].Type, b = section.Lanes[k].Type;
                if (a.IsForMovingVehicles() && b.IsForMovingVehicles() && !a.IsTrack() && !b.IsTrack() &&
                    AddSpiralLine(centre, length, section, edges, k))
                {
                    continue;
                }

                m_Strokes.Clear();
                RoadLineRules.Between(style, section.Class, section.SpeedLimit, carriageway, m_Facts, k, m_Strokes, section.CentreLine, section.EdgeLine);
                FollowStrip(k, Follow.LeftEdge); // where a tram stop moves it (#1286, RoadMeshBuilder.Stops.cs)
                m_LineOf = k;
                AddStrokes(centre, length, edges[k].x, m_Strokes);
            }

            m_LineOf = 0;
            m_Follow = Follow.Nothing;
            if (lanes > 0)
            {
                m_Strokes.Clear();
                RoadLineRules.OuterEdge(style, section.Class, section.SpeedLimit, m_Facts[0], right: false, m_Strokes, section.EdgeLine);
                AddStrokes(centre, length, edges[0].x, m_Strokes);
                m_Strokes.Clear();
                RoadLineRules.OuterEdge(style, section.Class, section.SpeedLimit, m_Facts[lanes - 1], right: true, m_Strokes, section.EdgeLine);
                AddStrokes(centre, length, edges[lanes - 1].y, m_Strokes);
            }
        }

        /// <summary>The strip whose left edge the strokes being drawn lie on (0: none in particular).</summary>
        int m_LineOf;

        /// <summary>Draws strokes along the curve, at their offsets from a line <paramref name="at"/> metres right of the centre: solid ones in pieces that follow the bend, dashed ones as dashes.</summary>
        void AddStrokes(in Bezier3 centre, float length, float at, List<MarkingStroke> strokes)
        {
            foreach (MarkingStroke stroke in strokes)
            {
                int subMesh = PaintSubMesh(stroke.Colour);
                float offset = at + stroke.Offset;
                if (!stroke.Dashed)
                {
                    int steps = math.max(1, (int)math.ceil(length / 3f));
                    for (int i = 0; i < steps; i++)
                    {
                        float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                        if (InDeckGap(t0, t1) || !LineShown(m_LineOf, (t0 + t1) * 0.5f)) continue;
                        AddPaint(centre, t0, t1, offset, subMesh);
                    }

                    continue;
                }

                m_Spans.Clear();
                RoadLineRules.Dashes(length, stroke.Dash, stroke.Gap, m_Spans);
                foreach ((float from, float to) in m_Spans)
                {
                    if (InDeckGap(from / length, to / length) || !LineShown(m_LineOf, (from + to) * 0.5f / length)) continue;
                    AddPaint(centre, from / length, to / length, offset, subMesh);
                }
            }
        }

        void AddPaint(in Bezier3 centre, float t0, float t1, float offset, int subMesh)
        {
            float3 p0 = centre.Position(t0) + centre.Right(t0) * (offset + ShiftAt(t0));
            float3 p1 = centre.Position(t1) + centre.Right(t1) * (offset + ShiftAt(t1));
            float3 r0 = centre.Right(t0) * MarkingHalfWidth;
            float3 r1 = centre.Right(t1) * MarkingHalfWidth;
            p0 = OnRoad(p0);
            p1 = OnRoad(p1);
            AddQuadUp(subMesh, p0 - r0, p0 + r0, p1 + r1, p1 - r1);
        }

        // ------------------------------------------------------------------ at a junction

        /// <summary>
        /// The paint and kerb ramps of one junction of the lane network: a stop line across each approach
        /// lane of a signalled or stop-controlled junction, a give-way line across each yielding one, an
        /// arrow on each lane marked for turns, a zebra crossing for each marked crossing (two dashed lines
        /// where the style has them for an unmarked one) and a dropped kerb at each end of a crossing.
        /// Laid where the lane network says, so it is drawn where the traffic and the people really go. A road's
        /// approaches to a level crossing get a stop line behind the barrier or the tram signal (#1141).
        /// </summary>
        public void AddJunctionMarkings(LaneNetwork net, int junctionIndex, bool deck)
        {
            if (net?.Junctions == null || net.SegmentLaneStart == null || junctionIndex < 0 || junctionIndex >= net.Junctions.Length)
            {
                return;
            }

            RoadMarkingStyle style = MarkingStyle ?? CurrentStyle();
            NetJunction junction = net.Junctions[junctionIndex];
            MarkingControl control = junction.Control switch
            {
                IntersectionControl.Signal => MarkingControl.Signal,
                IntersectionControl.Priority => MarkingControl.Priority,
                IntersectionControl.AllWayStop => MarkingControl.AllWayStop,
                IntersectionControl.Roundabout => MarkingControl.Roundabout,
                _ => MarkingControl.None,
            };

            bool wasOnDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                // A road across railway or tram track of its own: its approaches stop short of the barrier or signal (#1141).
                m_ArmIsTrack.Clear();
                for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
                {
                    m_ArmIsTrack.Add(IsTrackOnly(net, net.Arms[a].Segment));
                }

                bool levelCrossing = JunctionMarkingRules.IsLevelCrossing(m_ArmIsTrack);

                // The crossings' straight lines first (#1175), so the stop and give-way lines can stay behind them.
                FindCrossings(net, junction);

                for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
                {
                    NetArm arm = net.Arms[a];
                    if (arm.Segment < 0 || arm.Segment + 1 >= net.SegmentLaneStart.Length) continue;
                    MarkingApproach rule = arm.Rule == ApproachRule.Stop ? MarkingApproach.Stop
                        : arm.Rule == ApproachRule.Yield ? MarkingApproach.Yield : MarkingApproach.Major;
                    ApproachLine line = JunctionMarkingRules.LineFor(control, rule);
                    if (levelCrossing && !m_ArmIsTrack[a - junction.ArmStart]) line = JunctionMarkingRules.LevelCrossingLine(style, line);
                    if (!CrossingRules.StopBarAllowed(arm.Class, junction.InLine, control)) line = ApproachLine.None; // #1199: none on motorways and trunk roads, nor in line
                    bool crossing = HasCrossing(net, junction, arm.Segment);
                    float back = JunctionMarkingRules.LineBack(crossing, levelCrossing);
                    for (int i = net.SegmentLaneStart[arm.Segment]; i < net.SegmentLaneStart[arm.Segment + 1]; i++)
                    {
                        NetLane lane = net.Lanes[i];
                        if (lane.ToJunction != junctionIndex || lane.Direction == LaneDirection.Both) continue;
                        if (!JunctionMarkingRules.IsPaintedLane(lane.Type, lane.Surface)) continue;
                        AddApproachMarkings(style, lane, LaneArrows.Of(net, i), line, BehindCrossings(style, arm.Segment, lane, back) + arm.StopBack); // the player's own metres back (#1406)
                    }
                }

                AddThroughLines(net, junction, junctionIndex, control, style);

                foreach (FoundCrossing found in m_Found) AddCrossing(style, net, found);
            }
            finally
            {
                m_OnDeck = wasOnDeck;
            }
        }

        readonly List<ThroughLine> m_Through = new List<ThroughLine>();
        readonly List<bool> m_ArmIsTrack = new List<bool>();

        /// <summary>
        /// Whether a road of the lane network is track of its own (#1141): railway or tram track with no lane
        /// anything else drives, rides or walks along. Tram track in a street is part of the road.
        /// </summary>
        static bool IsTrackOnly(LaneNetwork net, int segment)
        {
            if (segment < 0 || segment + 1 >= net.SegmentLaneStart.Length) return false;
            bool track = false;
            for (int i = net.SegmentLaneStart[segment]; i < net.SegmentLaneStart[segment + 1] && i < net.Lanes.Length; i++)
            {
                LaneType type = net.Lanes[i].Type;
                if (type.IsTrack()) track = true;
                else if (type.IsForMovingVehicles() || type.IsWalkable()) return false;
            }

            return track;
        }

        /// <summary>
        /// The through road's lines across a junction (#1133, #1139): where two roads meet as one straight road and
        /// nothing stops either (<see cref="JunctionThroughLines.IsThrough"/>), their centre and lane lines run on over
        /// the junction, and the edge line of a road with no kerb crosses the mouth of a side road as the style says.
        /// </summary>
        void AddThroughLines(LaneNetwork net, in NetJunction junction, int junctionIndex, MarkingControl control, RoadMarkingStyle style)
        {
            int count = junction.ArmCount;
            if (count < 2 || count > 8 || junction.ArmStart + count > net.Arms.Length) return;
            var arms = new ThroughArm[count];
            var rules = new MarkingApproach[count];
            int major = 0;
            for (int n = 0; n < count; n++)
            {
                NetArm arm = net.Arms[junction.ArmStart + n];
                rules[n] = arm.Rule == ApproachRule.Stop ? MarkingApproach.Stop : arm.Rule == ApproachRule.Yield ? MarkingApproach.Yield : MarkingApproach.Major;
                if (rules[n] == MarkingApproach.Major) major++;
                arms[n] = ThroughArmOf(net, junctionIndex, arm);
                if (arms[n] != null && LineChoices != null) (arms[n].Centre, arms[n].EdgeLine) = LineChoices(arm.Segment);
            }

            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    if (arms[i] == null || arms[j] == null || !JunctionThroughLines.Continues(arms[i], arms[j])) continue;
                    if (!JunctionThroughLines.IsThrough(control, count, major, rules[i], rules[j])) continue;
                    var others = new List<(float x, float z)>();
                    for (int o = 0; o < count; o++)
                    {
                        if (o == i || o == j) continue;
                        float2 d = net.Arms[junction.ArmStart + o].Direction;
                        others.Add((d.x, d.y));
                    }

                    JunctionThroughLines.SideRoads(arms[i], others, out bool onRight, out bool onLeft);
                    m_Through.Clear();
                    JunctionThroughLines.Lines(style, arms[i], arms[j], onRight, onLeft, m_Through);
                    foreach (ThroughLine line in m_Through) AddThroughLine(line);
                }
            }
        }

        /// <summary>A road's strips where it meets the junction, from the lane network; null for a road with nothing painted (footway, track only) or one that loops back.</summary>
        static ThroughArm ThroughArmOf(LaneNetwork net, int junctionIndex, in NetArm arm)
        {
            if (arm.Segment < 0 || arm.Segment + 1 >= net.SegmentLaneStart.Length || arm.Class == RoadClass.Footway) return null;
            var found = new List<(int index, ArmStrip strip)>();
            float speed = 0f;
            for (int i = net.SegmentLaneStart[arm.Segment]; i < net.SegmentLaneStart[arm.Segment + 1] && i < net.Lanes.Length; i++)
            {
                NetLane lane = net.Lanes[i];
                if (lane.Pocket) continue;
                bool leavesAtEnd = lane.ToJunction == junctionIndex, leavesAtStart = lane.FromJunction == junctionIndex;
                if (leavesAtEnd == leavesAtStart)
                {
                    if (leavesAtEnd) return null;
                    continue;
                }

                float3 p = lane.Curve.Position(leavesAtEnd ? 1f : 0f);
                if (speed <= 0f && (lane.Type == LaneType.Driving || lane.Type == LaneType.Bus)) speed = lane.SpeedLimit;
                found.Add((lane.Index, new ArmStrip(new LaneFacts(lane.Type, lane.Direction, lane.Surface, lane.Change), p.x, p.y, p.z, lane.Width)));
            }

            if (found.Count == 0) return null;
            found.Sort((a, b) => a.index.CompareTo(b.index));
            var result = new ThroughArm { DirX = arm.Direction.x, DirZ = arm.Direction.y, AtStart = arm.AtStart, Class = arm.Class, SpeedLimit = speed };
            foreach ((int _, ArmStrip strip) in found) result.Strips.Add(strip);
            return result;
        }

        /// <summary>One line of paint straight across the junction: solid, or in the dashes of its stroke.</summary>
        void AddThroughLine(in ThroughLine line)
        {
            float3 a = new float3(line.AX, line.AY, line.AZ), b = new float3(line.BX, line.BY, line.BZ);
            float3 flat = new float3(b.x - a.x, 0f, b.z - a.z);
            float length = math.length(flat);
            if (length < 0.5f) return;
            float3 side = Bezier3.RightOf(flat / length) * MarkingHalfWidth;
            int subMesh = PaintSubMesh(line.Stroke.Colour);
            if (!line.Stroke.Dashed)
            {
                AddThroughSpan(a, b, 0f, 1f, side, subMesh);
                return;
            }

            m_Spans.Clear();
            RoadLineRules.Dashes(length, line.Stroke.Dash, line.Stroke.Gap, m_Spans);
            foreach ((float from, float to) in m_Spans) AddThroughSpan(a, b, from / length, to / length, side, subMesh);
        }

        void AddThroughSpan(float3 a, float3 b, float t0, float t1, float3 side, int subMesh)
        {
            float3 p0 = OnRoad(math.lerp(a, b, t0)), p1 = OnRoad(math.lerp(a, b, t1));
            AddQuadUp(subMesh, p0 - side, p0 + side, p1 + side, p1 - side);
        }

        static bool HasCrossing(LaneNetwork net, in NetJunction junction, int segment)
        {
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
            {
                NetTurn turn = net.Turns[t];
                if (turn.Type.IsCrossing() && net.Lanes[turn.From].Segment == segment) return true;
            }

            return false;
        }

        void AddApproachMarkings(RoadMarkingStyle style, in NetLane lane, TurnMask turns, ApproachLine line, float back)
        {
            float length = lane.Length > 0f ? lane.Length : lane.Curve.Length();
            // Back from the junction's edge (JunctionMarkingRules.LineBack): clear of a crossing at the mouth or a level
            // crossing's barrier, else just short of the edge.
            float width = math.max(1.2f, lane.Width - 0.1f);
            if (line != ApproachLine.None && length > back + 1f)
            {
                float t = 1f - back / length;
                float3 at = OnRoad(lane.Curve.Position(t));
                float3 along = lane.Curve.Direction(t), across = lane.Curve.Right(t);
                if (line == ApproachLine.Stop)
                {
                    AddPaintBar(at, along, across, -width * 0.5f, width * 0.5f, style.StopLineWidth, style);
                }
                else if (style.GiveWayTeeth)
                {
                    int teeth = math.max(1, (int)math.floor(width / 0.9f));
                    float step = width / teeth;
                    for (int n = 0; n < teeth; n++)
                    {
                        float x = -width * 0.5f + (n + 0.5f) * step;
                        // Points back at the driver, base on the line.
                        AddPaintTriangle(style, at + across * (x - step * 0.4f), at + across * (x + step * 0.4f), at - along * 0.7f + across * x);
                    }
                }
                else
                {
                    float period = style.GiveWayDash + style.GiveWayGap;
                    int dashes = math.max(1, (int)math.floor(width / period));
                    float used = dashes * period - style.GiveWayGap;
                    for (int n = 0; n < dashes; n++)
                    {
                        float from = -used * 0.5f + n * period;
                        AddPaintBar(at, along, across, from, from + style.GiveWayDash, style.StopLineWidth, style);
                    }
                }
            }

            if (style.LaneArrows && turns != TurnMask.None && length >= JunctionMarkingRules.ArrowMinLane + back)
            {
                float t = 1f - (back + JunctionMarkingRules.ArrowFromEnd) / length;
                float3 at = OnRoad(lane.Curve.Position(t));
                float3 along = lane.Curve.Direction(t), across = lane.Curve.Right(t);
                m_Shapes.Clear();
                JunctionMarkingRules.Arrow(turns, m_Shapes);
                foreach (ShapePoint[] part in m_Shapes)
                {
                    float3 p0 = at + across * part[0].X + along * part[0].Y, p1 = at + across * part[1].X + along * part[1].Y,
                        p2 = at + across * part[2].X + along * part[2].Y;
                    if (part.Length == 3)
                    {
                        AddPaintTriangle(style, p0, p1, p2);
                    }
                    else
                    {
                        float3 p3 = at + across * part[3].X + along * part[3].Y;
                        AddQuadUp(PaintSubMesh(style.LaneColour), p0, p1, p2, p3);
                    }
                }
            }
        }

        /// <summary>A bar of paint across a lane: from x0 to x1 right of <paramref name="at"/>, <paramref name="thick"/> metres along.</summary>
        void AddPaintBar(float3 at, float3 along, float3 across, float x0, float x1, float thick, RoadMarkingStyle style)
        {
            float3 h = along * (thick * 0.5f);
            AddQuadUp(PaintSubMesh(style.LaneColour), at + across * x0 - h, at + across * x1 - h, at + across * x1 + h, at + across * x0 + h);
        }

        void AddPaintTriangle(RoadMarkingStyle style, float3 a, float3 b, float3 c) => AddTriangleUp(PaintSubMesh(style.LaneColour), a, b, c);

        /// <summary>One crossing to paint at a junction: its turn, the straight line its paint lies on, and the road it crosses (-1 when it goes from one road to another).</summary>
        readonly struct FoundCrossing
        {
            public readonly NetTurn Turn;
            public readonly CrossingLine Line;
            public readonly int Segment;

            public FoundCrossing(in NetTurn turn, in CrossingLine line, int segment)
            {
                Turn = turn;
                Line = line;
                Segment = segment;
            }
        }

        readonly List<FoundCrossing> m_Found = new List<FoundCrossing>();

        /// <summary>
        /// The junction's crossings, each once however many turns carry it, with the straight line its paint lies on
        /// (#1175): kerb to kerb, square to the road it goes over (<see cref="CrossingPaint.Line"/>), not the walking
        /// path's curve, which the people walking keep.
        /// </summary>
        void FindCrossings(LaneNetwork net, in NetJunction junction)
        {
            m_Found.Clear();
            m_Crossed.Clear();
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
            {
                NetTurn turn = net.Turns[t];
                if (!turn.Type.IsCrossing() || turn.From < 0 || turn.To < 0 || turn.From >= net.Lanes.Length || turn.To >= net.Lanes.Length) continue;
                Bezier3 curve = turn.Curve;
                float length = turn.Length > 0f ? turn.Length : curve.Length();
                if (length < 2f) continue;
                float2 middle = curve.Position(0.5f).xz;
                bool seen = false;
                foreach (float2 other in m_Crossed)
                {
                    if (math.distancesq(other, middle) < 0.25f) seen = true;
                }

                if (seen) continue;
                m_Crossed.Add(middle);

                // The road it goes over: the arm both its pavements belong to.
                int segment = net.Lanes[turn.From].Segment;
                float2 direction = float2.zero;
                if (net.Lanes[turn.To].Segment == segment)
                {
                    for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
                    {
                        if (net.Arms[a].Segment != segment) continue;
                        direction = net.Arms[a].Direction;
                        break;
                    }
                }

                float3 p0 = curve.Position(0f), p1 = curve.Position(1f);
                if (!CrossingPaint.Line(p0.x, p0.y, p0.z, p1.x, p1.y, p1.z, direction.x, direction.y, out CrossingLine line)) continue;
                bool square = math.lengthsq(direction) > 1e-6f && math.abs(line.AlongX * direction.x + line.AlongZ * direction.y) > 0.99f;
                m_Found.Add(new FoundCrossing(turn, line, square ? segment : -1));
            }
        }

        /// <summary>An approach lane's line back from the junction: the rules' distance, or further where a crossing on its road needs it (#1175).</summary>
        float BehindCrossings(RoadMarkingStyle style, int segment, in NetLane lane, float back)
        {
            float3 end = lane.Curve.Position(1f);
            foreach (FoundCrossing found in m_Found)
            {
                if (found.Segment != segment) continue;
                float laneEnd = end.x * found.Line.AlongX + end.z * found.Line.AlongZ;
                back = CrossingPaint.LineBack(style, back, found.Line, laneEnd);
            }

            return back;
        }

        static float3 On(in CrossingLine line, float x, float along)
        {
            line.At(x, along, out float px, out float py, out float pz);
            return new float3(px, py, pz);
        }

        /// <summary>
        /// One crossing (#1118, #1175): zebra bars on its straight line for a marked one, each the same width and
        /// parallel to the road, two dashed edge lines for an unmarked one in styles that have them, and a kerb ramp
        /// at each of the line's two ends.
        /// </summary>
        void AddCrossing(RoadMarkingStyle style, LaneNetwork net, in FoundCrossing found)
        {
            CrossingLine line = found.Line;
            NetTurn turn = found.Turn;
            float3 across = new float3(line.AcrossX, 0f, line.AcrossZ), along = new float3(line.AlongX, 0f, line.AlongZ);
            float fromHalf = math.min(net.Lanes[turn.From].Width * 0.5f, line.Width * 0.3f);
            float toHalf = math.min(net.Lanes[turn.To].Width * 0.5f, line.Width * 0.3f);
            AddKerbRamp(On(line, fromHalf, 0f), across);
            AddKerbRamp(On(line, line.Width - toHalf, 0f), -across);
            float from = fromHalf + RampLength, to = line.Width - toHalf - RampLength;
            if (to - from < style.ZebraBar) return;

            int subMesh = PaintSubMesh(style.LaneColour);
            float half = style.ZebraLength * 0.5f;
            if (turn.Type == TurnType.Crosswalk)
            {
                m_Spans.Clear();
                CrossingPaint.Bars(style, line, fromHalf, toHalf, RampLength, m_Spans);
                foreach ((float a, float b) in m_Spans)
                {
                    float3 p0 = OnRoad(On(line, a, 0f)), p1 = OnRoad(On(line, b, 0f));
                    AddQuadUp(subMesh, p0 - along * half, p0 + along * half, p1 + along * half, p1 - along * half);
                }
            }
            else if (style.UnmarkedCrossingEdges)
            {
                float3 h = along * MarkingHalfWidth;
                foreach (float side in new[] { -half, half })
                {
                    for (float d = from; d + 0.5f <= to; d += 1f)
                    {
                        float3 p0 = OnRoad(On(line, d, side)), p1 = OnRoad(On(line, d + 0.5f, side));
                        AddQuadUp(subMesh, p0 - h, p0 + h, p1 + h, p1 - h);
                    }
                }
            }
        }

        /// <summary>
        /// A dropped kerb: a small ramp from the road's level up to the pavement's, over the kerb, where
        /// a crossing meets it. <paramref name="kerb"/> is on the kerb; <paramref name="intoRoad"/> points from the pavement out into the road.
        /// </summary>
        void AddKerbRamp(float3 kerb, float3 intoRoad)
        {
            intoRoad.y = 0f;
            intoRoad = math.normalizesafe(intoRoad);
            if (math.lengthsq(intoRoad) < 0.5f) return;
            float3 side = new float3(intoRoad.z, 0f, -intoRoad.x) * RampHalfWidth;
            float3 outer = kerb + intoRoad * RampLength;
            // Pavement height at the kerb, road height at the far edge: a gentle slope over the kerb's face.
            float3 k = m_OnDeck ? kerb : Flat(kerb), o = m_OnDeck ? outer : Flat(outer);
            AddQuadUp(PavementSubMesh, k - side + Up(PavementY + 0.012f), k + side + Up(PavementY + 0.012f),
                o + side + Up(AsphaltY + 0.012f), o - side + Up(AsphaltY + 0.012f));
        }
    }
}
