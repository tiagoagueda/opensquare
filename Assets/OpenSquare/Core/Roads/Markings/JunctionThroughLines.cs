using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>One strip of a road where it meets a junction: what the line rules need to know of it, and where its middle ends (x, height, z).</summary>
    public readonly struct ArmStrip
    {
        public readonly LaneFacts Facts;
        public readonly float X, Y, Z;
        public readonly float Width;

        public ArmStrip(LaneFacts facts, float x, float y, float z, float width)
        {
            Facts = facts;
            X = x;
            Y = y;
            Z = z;
            Width = width;
        }
    }

    /// <summary>One road meeting a junction, for the lines that run through it: its strips from the left edge to the right (looking from the segment's Start to its End), its direction and its limit.</summary>
    public sealed class ThroughArm
    {
        /// <summary>Unit direction away from the junction on the ground (x, z).</summary>
        public float DirX, DirZ;

        /// <summary>The junction is the segment's Start (so Start to End runs away from it).</summary>
        public bool AtStart;

        public RoadClass Class;
        public float SpeedLimit;

        /// <summary>The centre and edge lines the player chose for the road (#1139, #1406), in its own frame, Start to End.</summary>
        public CentreLineChoice Centre;
        public EdgeLineChoice EdgeLine;

        /// <summary>Strips by cross-section index, as lanes go.</summary>
        public readonly List<ArmStrip> Strips = new List<ArmStrip>();
    }

    /// <summary>A stretch of line to paint across a junction, from one road's end to the other's.</summary>
    public readonly struct ThroughLine
    {
        public readonly float AX, AY, AZ, BX, BY, BZ;
        public readonly MarkingStroke Stroke;

        public ThroughLine(float ax, float ay, float az, float bx, float by, float bz, MarkingStroke stroke)
        {
            AX = ax;
            AY = ay;
            AZ = az;
            BX = bx;
            BY = by;
            BZ = bz;
            Stroke = stroke;
        }
    }

    /// <summary>
    /// The lines of the through road across a junction (issues #1133, #1139): where two roads meet
    /// as one straight road and nothing stops either of them, the centre and lane lines run on over
    /// the junction's surface, and the edge line of a road with no kerb runs across the mouth of a side
    /// road (broken, or not at all, as the region's style says). A line is drawn only where both roads
    /// have it in the same place and the same kind. Pure.
    /// </summary>
    public static class JunctionThroughLines
    {
        /// <summary>The least cosine between the two arms' directions for them to be one road: about 20 degrees off straight.</summary>
        public const float StraightCos = -0.94f;

        /// <summary>How far apart the same line may lie on the two roads, metres.</summary>
        public const float MatchDistance = 0.6f;

        /// <summary>Whether two roads meet as one straight road (their directions away from the junction nearly opposite).</summary>
        public static bool Continues(ThroughArm a, ThroughArm b) => a.DirX * b.DirX + a.DirZ * b.DirZ <= StraightCos;

        /// <summary>
        /// Whether a pair of arms is a through road at a junction with this control: the roads of a plain
        /// joint of two, and the two main roads of a priority junction. Never at signals, all-way stops
        /// and roundabouts, where the approaches have their own paint.
        /// </summary>
        public static bool IsThrough(MarkingControl control, int arms, int majorArms, MarkingApproach a, MarkingApproach b)
        {
            if (control == MarkingControl.None) return arms == 2;
            return control == MarkingControl.Priority && a == MarkingApproach.Major && b == MarkingApproach.Major && majorArms == 2;
        }

        sealed class Placed
        {
            public float X, Y, Z;
            public MarkingStroke Stroke;
            public bool Edge;

            /// <summary>Which side of the through road (travelling from a to b) an edge line is on: -1 left, +1 right.</summary>
            public int Side;

            public bool Used;
        }

        /// <summary>
        /// The lines across a junction between arm <paramref name="a"/> and arm <paramref name="b"/>, added to <paramref name="into"/>.
        /// <paramref name="sideOnRight"/> and <paramref name="sideOnLeft"/> say whether another road leaves the junction on that side
        /// of the through road (travelling from a to b): the edge line there is the style's mouth line.
        /// </summary>
        public static void Lines(RoadMarkingStyle style, ThroughArm a, ThroughArm b, bool sideOnRight, bool sideOnLeft, List<ThroughLine> into)
        {
            if (a.Strips.Count < 1 || b.Strips.Count < 1) return;
            // Travelling from a to b: into the junction along a.
            float tx = -a.DirX, tz = -a.DirZ;
            List<Placed> pa = Place(style, a, tx, tz), pb = Place(style, b, tx, tz);
            foreach (Placed one in pa)
            {
                Placed other = null;
                float best = MatchDistance * MatchDistance;
                foreach (Placed p in pb)
                {
                    if (p.Used || p.Edge != one.Edge || p.Stroke.Dashed != one.Stroke.Dashed || p.Stroke.Colour != one.Stroke.Colour) continue;
                    float lateral = (p.X - one.X) * tz - (p.Z - one.Z) * tx, d = lateral * lateral; // side by side across the road, not along it
                    if (d <= best)
                    {
                        best = d;
                        other = p;
                    }
                }

                if (other == null) continue;
                other.Used = true;
                MarkingStroke stroke = one.Stroke;
                if (one.Edge && ((one.Side > 0 && sideOnRight) || (one.Side < 0 && sideOnLeft)))
                {
                    // The edge line across a side road's mouth.
                    if (style.MouthEdge == EdgeLineKind.None) continue;
                    if (style.MouthEdge == EdgeLineKind.Dashed)
                    {
                        style.Dash(a.SpeedLimit, out float dash, out float gap);
                        stroke = new MarkingStroke(0f, true, one.Stroke.Colour, dash, gap);
                    }
                    else
                    {
                        stroke = new MarkingStroke(0f, false, one.Stroke.Colour);
                    }
                }

                into.Add(new ThroughLine(one.X, one.Y, one.Z, other.X, other.Y, other.Z, stroke));
            }
        }

        /// <summary>Whether a road has another leaving on each side of the line from arm a to arm b: from <paramref name="others"/>' directions away from the junction.</summary>
        public static void SideRoads(ThroughArm a, IEnumerable<(float x, float z)> others, out bool onRight, out bool onLeft)
        {
            onRight = onLeft = false;
            // Travelling from a into the junction: forward is -a.Dir, right is (forward.z, -forward.x).
            float fx = -a.DirX, fz = -a.DirZ, rx = fz, rz = -fx;
            foreach ((float x, float z) in others)
            {
                float side = x * rx + z * rz;
                if (side > 0.1f) onRight = true;
                else if (side < -0.1f) onLeft = true;
            }
        }

        static List<Placed> Place(RoadMarkingStyle style, ThroughArm arm, float tx, float tz)
        {
            var placed = new List<Placed>();
            int n = arm.Strips.Count;
            // The road's frame, Start to End: away from the junction at its Start, towards it at its End.
            float ux = arm.AtStart ? arm.DirX : -arm.DirX, uz = arm.AtStart ? arm.DirZ : -arm.DirZ;
            float rx = uz, rz = -ux;
            // Right of the road is right of the through road when its frame runs the way the through road does.
            int rightIs = ux * tx + uz * tz >= 0f ? 1 : -1;
            var facts = new List<LaneFacts>(n);
            float carriageway = 0f;
            foreach (ArmStrip strip in arm.Strips)
            {
                facts.Add(strip.Facts);
                if (strip.Facts.IsRoadLane) carriageway += strip.Width;
            }

            var strokes = new List<MarkingStroke>();
            for (int k = 1; k < n; k++)
            {
                ArmStrip lo = arm.Strips[k - 1], hi = arm.Strips[k];
                // Only the lines between traffic lanes run through; kerbside strips end at the junction.
                if (!lo.Facts.IsRoadLane || !hi.Facts.IsRoadLane) continue;
                strokes.Clear();
                RoadLineRules.Between(style, arm.Class, arm.SpeedLimit, carriageway, facts, k, strokes, arm.Centre, arm.EdgeLine);
                float mx = (lo.X + hi.X) * 0.5f, my = (lo.Y + hi.Y) * 0.5f, mz = (lo.Z + hi.Z) * 0.5f;
                foreach (MarkingStroke stroke in strokes)
                {
                    placed.Add(new Placed { X = mx + rx * stroke.Offset, Y = my, Z = mz + rz * stroke.Offset, Stroke = stroke });
                }
            }

            if (n > 0)
            {
                AddEdge(style, arm, facts[0], arm.Strips[0], -1, rx, rz, rightIs, placed);
                AddEdge(style, arm, facts[n - 1], arm.Strips[n - 1], +1, rx, rz, rightIs, placed);
            }

            return placed;
        }

        static void AddEdge(RoadMarkingStyle style, ThroughArm arm, LaneFacts facts, ArmStrip strip, int frameSide, float rx, float rz, int rightIs, List<Placed> placed)
        {
            var strokes = new List<MarkingStroke>();
            RoadLineRules.OuterEdge(style, arm.Class, arm.SpeedLimit, facts, frameSide > 0, strokes, arm.EdgeLine);
            foreach (MarkingStroke stroke in strokes)
            {
                float along = frameSide * strip.Width * 0.5f + stroke.Offset;
                placed.Add(new Placed
                {
                    X = strip.X + rx * along,
                    Y = strip.Y,
                    Z = strip.Z + rz * along,
                    Stroke = stroke,
                    Edge = true,
                    Side = frameSide * rightIs,
                });
            }
        }
    }
}
