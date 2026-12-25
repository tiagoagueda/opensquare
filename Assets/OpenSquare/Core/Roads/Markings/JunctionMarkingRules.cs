using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>What a junction's control is, as far as paint is concerned (<c>IntersectionControl</c>, without Unity).</summary>
    public enum MarkingControl : byte
    {
        None,
        Signal,
        Priority,
        AllWayStop,
        Roundabout,
    }

    /// <summary>What an approach to a priority junction must do (<c>ApproachRule</c>, without Unity).</summary>
    public enum MarkingApproach : byte
    {
        Major,
        Yield,
        Stop,
    }

    /// <summary>The line across an approach lane at a junction.</summary>
    public enum ApproachLine : byte
    {
        None,
        /// <summary>A solid stop line.</summary>
        Stop,
        /// <summary>A dashed give-way line, with triangles where the style has them.</summary>
        GiveWay,
    }

    /// <summary>The sign beside an approach that tells the driver what to do at the junction.</summary>
    public enum ApproachSign : byte
    {
        None,
        GiveWay,
        Stop,
    }

    /// <summary>One part of a painted shape in a lane's own frame: a convex polygon of three or four points, metres right and forward.</summary>
    public readonly struct ShapePoint
    {
        public readonly float X, Y;

        public ShapePoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// The paint at junctions (issues #1133, #1118): stop and give-way lines from the junction's
    /// control, the lane arrows of the turns a lane is marked for, and the bars of a zebra crossing. Pure.
    /// </summary>
    public static class JunctionMarkingRules
    {
        /// <summary>How the line across an approach lane is drawn: signals and all-way stops have a stop line, the minor road of a priority junction its rule's line.</summary>
        public static ApproachLine LineFor(MarkingControl control, MarkingApproach rule) => control switch
        {
            MarkingControl.Signal => ApproachLine.Stop,
            MarkingControl.AllWayStop => ApproachLine.Stop,
            MarkingControl.Priority => rule == MarkingApproach.Stop ? ApproachLine.Stop : rule == MarkingApproach.Yield ? ApproachLine.GiveWay : ApproachLine.None,
            // Entries to a roundabout give way to the ring; the ring's own lanes (a major road) do not.
            MarkingControl.Roundabout => rule == MarkingApproach.Major ? ApproachLine.None : ApproachLine.GiveWay,
            _ => ApproachLine.None,
        };

        /// <summary>
        /// The sign an approach has (#1133): the rules give a road give-way or stop at a priority junction, every road
        /// stops at an all-way stop and the entries of a roundabout give way. None on the main road, at signals and elsewhere.
        /// </summary>
        public static ApproachSign SignFor(MarkingControl control, MarkingApproach rule) => control switch
        {
            MarkingControl.Priority => rule == MarkingApproach.Stop ? ApproachSign.Stop : rule == MarkingApproach.Yield ? ApproachSign.GiveWay : ApproachSign.None,
            MarkingControl.AllWayStop => ApproachSign.Stop,
            MarkingControl.Roundabout => rule == MarkingApproach.Major ? ApproachSign.None : ApproachSign.GiveWay,
            _ => ApproachSign.None,
        };

        /// <summary>
        /// How far back from where a road meets a level crossing its stop line lies, metres (#1141): behind the
        /// barrier or the tram crossing's signal, which stand a metre and a half back, so traffic waits short of them.
        /// </summary>
        public const float LevelCrossingStopBack = 3.2f;

        /// <summary>
        /// The line across a road's approach lane at a level crossing (#1141): a stop line where the region's style
        /// has one, else the line <paramref name="otherwise"/> the junction gives it (a minor road's give-way line).
        /// </summary>
        public static ApproachLine LevelCrossingLine(RoadMarkingStyle style, ApproachLine otherwise) =>
            style != null && style.LevelCrossingStopLine ? ApproachLine.Stop : otherwise;

        /// <summary>
        /// How far back from the junction's edge the line across an approach lane lies, metres: clear of a
        /// pedestrian crossing at the mouth (3.6 m), behind a level crossing's barrier or signal
        /// (<see cref="LevelCrossingStopBack"/>), else just short of the edge (0.6 m).
        /// </summary>
        public static float LineBack(bool pedestrianCrossing, bool levelCrossing)
        {
            float back = pedestrianCrossing ? 3.6f : 0.6f;
            return levelCrossing ? System.Math.Max(back, LevelCrossingStopBack) : back;
        }

        /// <summary>
        /// Whether a junction is a level crossing as far as paint goes: one of its roads is track of its own (railway
        /// or tram track with nothing else moving or walking along it) and another is a road.
        /// <paramref name="armIsTrack"/> says, arm by arm, whether it is track only.
        /// </summary>
        public static bool IsLevelCrossing(IReadOnlyList<bool> armIsTrack)
        {
            bool track = false, road = false;
            foreach (bool t in armIsTrack)
            {
                if (t) track = true;
                else road = true;
            }

            return track && road;
        }

        /// <summary>Whether a lane is one a line or arrow is painted on: a traffic lane on paving.</summary>
        public static bool IsPaintedLane(LaneType type, Surface surface) =>
            (type == LaneType.Driving || type == LaneType.Bus) && RoadLineRules.IsPaintable(surface);

        /// <summary>Whether a stop or give-way line is painted across a lane: a traffic lane or a cycle lane on paving (#1625).</summary>
        public static bool HasApproachLine(LaneType type, Surface surface) =>
            IsPaintedLane(type, surface) || type == LaneType.Biking && RoadLineRules.IsPaintable(surface);

        /// <summary>How far a give-way line's teeth reach back from it towards the driver, metres.</summary>
        public const float TeethDepth = 0.7f;

        /// <summary>From the middle of an approach's line back to the edge of the paint that faces the driver, metres: where a vehicle's front stops (#1625).</summary>
        public static float NearEdge(RoadMarkingStyle style, ApproachLine line) => line == ApproachLine.None ? 0f
            : line == ApproachLine.GiveWay && style.GiveWayTeeth ? TeethDepth : style.StopLineWidth * 0.5f;

        /// <summary>The shortest lane that gets an arrow, metres: the arrow's tail is <see cref="ArrowFromEnd"/> back from the line and it is 4.6 m long.</summary>
        public const float ArrowMinLane = 14f;

        /// <summary>Distance from the end of the lane to the arrow's tail, metres.</summary>
        public const float ArrowFromEnd = 10f;

        /// <summary>
        /// The arrow for a lane marked with these turns, as parts (quads and triangles) in the lane's
        /// frame: x to the right, y forward, from the tail at 0. Empty for no marking.
        /// </summary>
        public static void Arrow(TurnMask turns, List<ShapePoint[]> into)
        {
            turns &= ~TurnMask.UTurn;
            if (turns == TurnMask.None) return;
            bool straight = (turns & TurnMask.Straight) != 0;
            bool left = (turns & TurnMask.Left) != 0, right = (turns & TurnMask.Right) != 0;
            bool slightLeft = (turns & TurnMask.SlightLeft) != 0, slightRight = (turns & TurnMask.SlightRight) != 0;
            bool branches = left || right || slightLeft || slightRight;
            const float Half = 0.1f;
            float stemTop = straight ? 3.6f : (branches ? 1.6f : 3.6f);
            into.Add(new[] { new ShapePoint(-Half, 0f), new ShapePoint(Half, 0f), new ShapePoint(Half, stemTop), new ShapePoint(-Half, stemTop) });
            if (straight)
            {
                into.Add(new[] { new ShapePoint(-0.45f, stemTop), new ShapePoint(0.45f, stemTop), new ShapePoint(0f, stemTop + 1f) });
            }

            if (left) Branch(-65f, stemTop, 1.6f, into);
            if (right) Branch(65f, stemTop, 1.6f, into);
            if (slightLeft && !left) Branch(-30f, stemTop, 1.8f, into);
            if (slightRight && !right) Branch(30f, stemTop, 1.8f, into);
        }

        /// <summary>A branch leaving the stem's top at an angle (degrees, positive to the right), with its head.</summary>
        static void Branch(float degrees, float fromY, float length, List<ShapePoint[]> into)
        {
            const float Half = 0.1f;
            // Start a little below the stem's top so the branch meets it.
            float rad = degrees * (float)System.Math.PI / 180f;
            float dx = (float)System.Math.Sin(rad), dy = (float)System.Math.Cos(rad);
            float nx = dy, ny = -dx; // Perpendicular, to the right of the branch.
            float bx = 0f, by = fromY - 0.2f;
            float ex = bx + dx * length, ey = by + dy * length;
            into.Add(new[]
            {
                new ShapePoint(bx - nx * Half, by - ny * Half), new ShapePoint(bx + nx * Half, by + ny * Half),
                new ShapePoint(ex + nx * Half, ey + ny * Half), new ShapePoint(ex - nx * Half, ey - ny * Half),
            });
            const float HeadHalf = 0.45f, HeadLength = 0.9f;
            into.Add(new[]
            {
                new ShapePoint(ex - nx * HeadHalf, ey - ny * HeadHalf), new ShapePoint(ex + nx * HeadHalf, ey + ny * HeadHalf),
                new ShapePoint(ex + dx * HeadLength, ey + dy * HeadLength),
            });
        }

        /// <summary>
        /// Where the bars of a zebra crossing lie along its walking path: from-to distances, metres,
        /// in the middle of the stretch between <paramref name="from"/> and <paramref name="to"/> (the kerbs), bars thick and gaps wide as the style says.
        /// </summary>
        public static void ZebraBars(RoadMarkingStyle style, float from, float to, List<(float from, float to)> into)
        {
            float span = to - from, period = style.ZebraBar + style.ZebraGap;
            if (span < style.ZebraBar || period <= 0f) return;
            int count = (int)System.Math.Floor((span + style.ZebraGap) / period);
            if (count < 1) return;
            float used = count * style.ZebraBar + (count - 1) * style.ZebraGap;
            float start = from + (span - used) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float a = start + i * period;
                into.Add((a, a + style.ZebraBar));
            }
        }
    }
}
