using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The corner of a junction between two neighbouring arms (#1126, #1127,
    /// #1131): the line of the kerb, where the junction's surface stops, and
    /// the line of the back of the pavement, from one arm's end to the next.
    /// The pavement lies between them; the junction's surface lies inside the
    /// kerb line, so it never reaches past a pavement.
    ///
    /// <list type="bullet">
    /// <item>Inside a sharp angle the kerbs run on until they meet, at a nose:
    /// the space between the two roads beyond it is a gore of pavement, not
    /// road surface (#1126). The pavement takes that nose too, so no grass
    /// shows at the inner corner of a bend (#1127).</item>
    /// <item>Round the outside of a wide gap (more than half a turn) the kerb and
    /// the pavement run on round the node: to the corner where their lines
    /// meet when the gap is no more than three quarters of a turn, otherwise
    /// round the node on an arc (#1131, and the outside of a sharp bend, #1126).</item>
    /// <item>Otherwise the kerb runs straight across from one arm to the next.</item>
    /// </list>
    ///
    /// Plain maths on the ground plane (x east, y north), tested without Unity.
    /// </summary>
    public static class JunctionCorners
    {
        /// <summary>Where three or more arms meet, a gap narrower than this (degrees) gets a nose; wider gaps keep a straight kerb, which leaves turning room.</summary>
        public const float NoseGapDegrees = 60f;

        /// <summary>The widest gap (degrees) whose outside is a corner where the edges meet; wider ones go round the node on an arc.</summary>
        public const float MitreGapDegrees = 270f;

        /// <summary>An arc round the outside of a wide gap has a point at least every so many degrees.</summary>
        public const float ArcStepDegrees = 15f;

        /// <summary>How far behind the arms' ends, in half-widths of the wider road, two edges may still be run on to meet.</summary>
        public const float Reach = 4f;

        /// <summary>One arm's side facing the gap.</summary>
        public struct Side
        {
            /// <summary>The end of the arm's centre line, where its own mesh stops.</summary>
            public Vector2 End;

            /// <summary>Unit direction from the node out along the arm.</summary>
            public Vector2 Away;

            /// <summary>Unit direction square to <see cref="Away"/>, towards the gap.</summary>
            public Vector2 Normal;

            /// <summary>From the centre line to the kerb (the edge of the carriageway) and to the back of the pavement (the road's outer edge), towards the gap, metres.</summary>
            public float Kerb, Back;

            public readonly Vector2 KerbEnd => End + Normal * Kerb;
            public readonly Vector2 BackEnd => End + Normal * Back;
        }

        /// <summary>An arm's side facing the gap on its left (counter-clockwise), looking away from the node: the gap to the next arm round.</summary>
        public static Side LeftSide(Vector2 end, Vector2 away, float kerbOffset, float backOffset)
        {
            away = Vector2.Normalize(away);
            // Offsets are to the right of the arm, so its left edges are negative.
            return new Side { End = end, Away = away, Normal = new Vector2(-away.Y, away.X), Kerb = -kerbOffset, Back = -backOffset };
        }

        /// <summary>An arm's side facing the gap on its right (clockwise), looking away from the node: the gap from the arm before it.</summary>
        public static Side RightSide(Vector2 end, Vector2 away, float kerbOffset, float backOffset)
        {
            away = Vector2.Normalize(away);
            return new Side { End = end, Away = away, Normal = new Vector2(away.Y, -away.X), Kerb = kerbOffset, Back = backOffset };
        }

        /// <summary>Counter-clockwise angle from <paramref name="from"/> to <paramref name="to"/>, radians in [0, 2π).</summary>
        public static float Gap(Vector2 from, Vector2 to)
        {
            double angle = Math.Atan2(to.Y, to.X) - Math.Atan2(from.Y, from.X);
            if (angle < 0.0) angle += 2.0 * Math.PI;
            return (float)angle;
        }

        /// <summary>
        /// The corner between arm <paramref name="a"/> (its left side) and the
        /// next arm counter-clockwise, <paramref name="b"/> (its right side),
        /// <paramref name="gap"/> radians apart, round <paramref name="node"/>.
        /// Fills <paramref name="kerb"/> and <paramref name="back"/> with as many
        /// points each, from a's end to b's: the kerb line and the back of the
        /// pavement, point by point across from each other. <paramref name="nose"/>
        /// lets the kerbs of an inside corner run on to meet; <paramref name="runBack"/>
        /// lets them run back further than <see cref="Reach"/> half-widths
        /// (metres), as far as the node behind arms cut back far (#1200).
        /// </summary>
        public static void Corner(in Side a, in Side b, Vector2 node, float gap, bool nose, List<Vector2> kerb, List<Vector2> back, float runBack = 0f)
        {
            kerb.Clear();
            back.Clear();
            Vector2 ka = a.KerbEnd, kb = b.KerbEnd, ba = a.BackEnd, bb = b.BackEnd;
            float limit = Math.Max(runBack, Reach * Math.Max(Math.Max(Math.Abs(a.Back), Math.Abs(b.Back)), 0.5f));
            kerb.Add(ka);
            back.Add(ba);

            if (gap > Math.PI + 1e-3)
            {
                // The outside of the node: a corner where the edges meet, or round the node.
                if (gap <= MitreGapDegrees * Math.PI / 180.0 &&
                    Meet(ka, a.Away, kb, b.Away, limit, out Vector2 kerbCorner) &&
                    Meet(ba, a.Away, bb, b.Away, limit, out Vector2 backCorner))
                {
                    kerb.Add(kerbCorner);
                    back.Add(backCorner);
                }
                else
                {
                    Round(a, b, node, gap, kerb, back);
                }
            }
            else if (nose && gap < Math.PI - 1e-3 && Meet(ka, a.Away, kb, b.Away, limit, out Vector2 tip))
            {
                // Inside: the kerbs run on to meet, and the pavements with them.
                kerb.Add(tip);
                back.Add(Meet(ba, a.Away, bb, b.Away, limit, out Vector2 behind) ? behind : (ba + bb) * 0.5f);
            }

            kerb.Add(kb);
            back.Add(bb);
        }

        /// <summary>
        /// Points round the node from a's edges, run back to beside the node, to
        /// b's: an arc for the kerb and one for the back of the pavement.
        /// </summary>
        static void Round(in Side a, in Side b, Vector2 node, float gap, List<Vector2> kerb, List<Vector2> back)
        {
            // Each arm's edges run back along it to level with the node.
            float alongA = Vector2.Dot(a.End - node, a.Away), alongB = Vector2.Dot(b.End - node, b.Away);
            Vector2 footA = a.End - a.Away * Math.Max(0f, alongA), footB = b.End - b.Away * Math.Max(0f, alongB);
            float sweep = gap - (float)Math.PI; // a's normal round to b's, the long way
            int steps = Math.Max(1, (int)Math.Ceiling(sweep / (ArcStepDegrees * Math.PI / 180.0)));
            for (int j = 0; j <= steps; j++)
            {
                float f = j / (float)steps;
                Vector2 normal = Rotate(a.Normal, sweep * f);
                Vector2 centre = Vector2.Lerp(footA, footB, f);
                kerb.Add(centre + normal * Lerp(a.Kerb, b.Kerb, f));
                back.Add(centre + normal * Lerp(a.Back, b.Back, f));
            }
        }

        /// <summary>
        /// Where two edges, each from a point at an arm's end running out along
        /// it (<paramref name="d1"/>, <paramref name="d2"/>, away from the node),
        /// meet when run back towards the node: at the ends or behind both, by no
        /// more than <paramref name="limit"/>. False where they meet ahead of
        /// either end, or not at all.
        /// </summary>
        public static bool Meet(Vector2 p1, Vector2 d1, Vector2 p2, Vector2 d2, float limit, out Vector2 point)
        {
            point = default;
            const float tolerance = 0.05f;
            float denominator = d2.X * d1.Y - d2.Y * d1.X; // cross(d1, -d2)
            if (Math.Abs(denominator) < 1e-4f)
            {
                return false;
            }

            Vector2 q = p2 - p1;
            float s = (q.Y * d2.X - q.X * d2.Y) / denominator; // along d1
            float t = (d1.X * q.Y - d1.Y * q.X) / denominator; // along d2
            if (s > tolerance || t > tolerance || s < -limit || t < -limit)
            {
                return false;
            }

            point = p1 + d1 * s;
            return true;
        }

        static Vector2 Rotate(Vector2 v, float radians)
        {
            float c = (float)Math.Cos(radians), s = (float)Math.Sin(radians);
            return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
        }

        static float Lerp(float a, float b, float f) => a + (b - a) * f;
    }
}
