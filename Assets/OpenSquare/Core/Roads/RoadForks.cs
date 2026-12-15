using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Roads that leave a node at a sharp angle drawn as a fork (#1125, decided
    /// by the maintainer 14 Dec 2026): the two roads run side by side until they
    /// part, with a gore between them, instead of through each other. Only the
    /// drawing changes: each road is pushed sideways near the node, away from
    /// the other, so its inner edge stays on its own side of the line halving
    /// the angle, and eased back onto its own centre line where the two have
    /// parted. Plain maths on the ground plane (x east, y north).
    /// </summary>
    public static class RoadForks
    {
        /// <summary>One road leaving the node.</summary>
        public struct Arm
        {
            /// <summary>Unit direction away from the node.</summary>
            public Vector2 Direction;

            /// <summary>From the centre line to the road's left and right outer edges, looking away from the node, metres.</summary>
            public float LeftHalf, RightHalf;

            /// <summary>The segment's length, metres.</summary>
            public float Length;

            /// <summary>Whether it may be drawn as one side of a fork: a road on the ground (not track, a viaduct, nor a roundabout's ring).</summary>
            public bool CanFork;
        }

        /// <summary>How one arm of a fork is drawn. The default is an arm in no fork.</summary>
        public struct Side
        {
            public bool InFork;

            /// <summary>The other arm of the fork (an index into the arms given).</summary>
            public int Partner;

            /// <summary>True for the arm clockwise of the other: it lies to the right of the line halving the angle.</summary>
            public bool OnRight;

            /// <summary>Unit direction halving the angle between the two arms, away from the node.</summary>
            public Vector2 Bisector;

            /// <summary>Unit direction the arm is pushed: square to <see cref="Bisector"/>, towards the arm's own side.</summary>
            public Vector2 Push;

            /// <summary>The arm's half-width on the side of the other arm, metres.</summary>
            public float Inner;

            /// <summary>Sine and cosine of half the angle between the arms.</summary>
            public float Sin, Cos;

            /// <summary>The segment's length, metres: the push fades out over its last quarter, so its far end stays put.</summary>
            public float Length;
        }

        /// <summary>A fork's inner edges cross no nearer than this anyway, metres: closer than that, a plain junction does.</summary>
        public const float MinReach = 20f;

        /// <summary>Nor nearer than this many times the two roads' half-widths together.</summary>
        public const float ReachPerWidth = 2.5f;

        /// <summary>As <see cref="Lanes.IntersectionGeometry.MaxTrimShare"/>: further out than this share of the shorter road, its trim cannot reach, so the roads would overlap.</summary>
        public const float TrimShare = 0.45f;

        /// <summary>The gore opens at this share of the rate the roads part, from the node, so it is a wedge from the start.</summary>
        public const float GoreOpening = 1f / 3f;

        /// <summary>Over this share of the segment, at its far end, the push fades out.</summary>
        public const float FadeShare = 0.25f;

        /// <summary>Where the inner edges of two neighbouring roads cross, metres from the node along the further: <paramref name="innerA"/> is the first's half-width towards the second (counter-clockwise of it), <paramref name="angle"/> the angle between them, radians.</summary>
        public static float InnerCrossing(float innerA, float innerB, float angle)
        {
            float s = (float)Math.Sin(angle * 0.5f), c = (float)Math.Cos(angle * 0.5f);
            if (s < 1e-4f)
            {
                return float.MaxValue;
            }

            float a = ((innerA + innerB) * c - (innerA - innerB) * s * s / c) / (2f * s);
            float b = a + (innerA - innerB) * s / c;
            return Math.Max(a, b);
        }

        /// <summary>Whether two neighbouring roads, <paramref name="angle"/> apart (radians), are drawn as a fork: their inner edges would cross further out than a junction reaches.</summary>
        public static bool Forks(float innerA, float innerB, float lengthA, float lengthB, float angle)
        {
            if (!(angle > 0f) || angle >= (float)Math.PI * 0.5f)
            {
                return false;
            }

            float reach = Math.Min(Math.Max(MinReach, ReachPerWidth * (innerA + innerB)), TrimShare * Math.Min(lengthA, lengthB));
            return InnerCrossing(innerA, innerB, angle) > reach;
        }

        /// <summary>
        /// The least angle between two roads of these half-widths and lengths that
        /// is built as a plain junction, radians; below it they fork. Wider roads
        /// need a wider angle: two avenues more than two footpaths.
        /// </summary>
        public static float LeastAngle(float innerA, float innerB, float lengthA, float lengthB)
        {
            float low = 1e-3f, high = (float)Math.PI * 0.5f;
            for (int i = 0; i < 40; i++)
            {
                float mid = (low + high) * 0.5f;
                if (Forks(innerA, innerB, lengthA, lengthB, mid)) low = mid;
                else high = mid;
            }

            return high;
        }

        static float Angle(Vector2 d) => (float)Math.Atan2(d.Y, d.X);

        /// <summary>
        /// Which arms fork, and how each is drawn (in the arms' order). Arms are
        /// taken counter-clockwise; a pair of neighbours whose inner edges would
        /// cross too far out (<see cref="Forks"/>) is a fork. An arm is in one
        /// fork at most, the sharpest. Deterministic: ties go by input order.
        /// </summary>
        public static Side[] Plan(IReadOnlyList<Arm> arms)
        {
            int count = arms.Count;
            var sides = new Side[count];
            if (count < 2)
            {
                return sides;
            }

            var order = new int[count];
            for (int i = 0; i < count; i++) order[i] = i;
            Array.Sort(order, (x, y) =>
            {
                int byAngle = Angle(arms[x].Direction).CompareTo(Angle(arms[y].Direction));
                return byAngle != 0 ? byAngle : x.CompareTo(y);
            });

            // Candidate pairs: each arm and its counter-clockwise neighbour, sharpest first.
            var pairs = new List<(float Gap, int A, int B)>();
            for (int k = 0; k < count; k++)
            {
                int a = order[k], b = order[(k + 1) % count];
                if (a == b || !arms[a].CanFork || !arms[b].CanFork) continue;
                float gap = Angle(arms[b].Direction) - Angle(arms[a].Direction);
                if (gap < 0f) gap += 2f * (float)Math.PI;
                if (Forks(arms[a].LeftHalf, arms[b].RightHalf, arms[a].Length, arms[b].Length, gap))
                {
                    pairs.Add((gap, a, b));
                }
            }

            pairs.Sort((x, y) => x.Gap != y.Gap ? x.Gap.CompareTo(y.Gap) : x.A.CompareTo(y.A));
            foreach ((float gap, int a, int b) in pairs)
            {
                if (sides[a].InFork || sides[b].InFork) continue;
                Vector2 bisector = Vector2.Normalize(Vector2.Normalize(arms[a].Direction) + Vector2.Normalize(arms[b].Direction));
                float s = (float)Math.Sin(gap * 0.5f), c = (float)Math.Cos(gap * 0.5f);
                Vector2 right = StripJoints.RightOf(bisector);
                // a is clockwise of b: on the bisector's right, b on its left.
                sides[a] = new Side { InFork = true, Partner = b, OnRight = true, Bisector = bisector, Push = right, Inner = arms[a].LeftHalf, Sin = s, Cos = c, Length = arms[a].Length };
                sides[b] = new Side { InFork = true, Partner = a, OnRight = false, Bisector = bisector, Push = -right, Inner = arms[b].RightHalf, Sin = s, Cos = c, Length = arms[b].Length };
            }

            return sides;
        }

        /// <summary>
        /// How far the arm's centre line is drawn from the bisector, <paramref name="distance"/>
        /// metres from the node along the arm: its inner edge on the bisector at
        /// the node, the gore opening between, and its own line once it is
        /// further out (a smooth maximum, so there is no kink where they part).
        /// </summary>
        public static float DrawnOffset(in Side side, float distance)
        {
            distance = Math.Max(0f, distance);
            float own = distance * side.Sin;
            float beside = side.Inner * side.Cos + distance * side.Sin * GoreOpening;
            float blend = Math.Max(0.5f, side.Inner * 0.5f);
            return SmoothMax(beside, own, blend);
        }

        /// <summary>How far the arm is pushed sideways (along <see cref="Side.Push"/>) at a distance from the node, metres; 0 once it has parted, and fading out at the segment's far end.</summary>
        public static float Shift(in Side side, float distance)
        {
            if (!side.InFork)
            {
                return 0f;
            }

            // DrawnOffset less the arm's own offset, worked out from the gap between
            // the two so it is exactly 0 once they have parted: subtracting the
            // smooth maximum from its larger term left a rounding crumb under Mono,
            // which may keep one of the two products in double precision.
            distance = Math.Max(0f, distance);
            float own = distance * side.Sin;
            float beside = side.Inner * side.Cos + distance * side.Sin * GoreOpening;
            float shift = SmoothMaxExcess(beside - own, Math.Max(0.5f, side.Inner * 0.5f));
            if (shift <= 0f)
            {
                return 0f;
            }

            float fade = side.Length > 0f ? (side.Length - distance) / (FadeShare * side.Length) : 1f;
            return shift * (fade < 0f ? 0f : fade > 1f ? 1f : fade);
        }

        /// <summary>The gore's width on the arm's side of the bisector, at a distance from the node, metres: from nothing at the node.</summary>
        public static float GoreHalfWidth(in Side side, float distance) =>
            side.InFork ? Math.Max(0f, DrawnOffset(side, distance) - side.Inner * side.Cos) : 0f;

        /// <summary>Where the arm has parted from the other, metres from the node: from there on it is drawn on its own line, and the gore ends.</summary>
        public static float PartsAt(in Side side)
        {
            if (!side.InFork || side.Sin < 1e-4f)
            {
                return 0f;
            }

            float open = side.Sin * (1f - GoreOpening);
            float blend = Math.Max(0.5f, side.Inner * 0.5f);
            return (side.Inner * side.Cos + blend) / open;
        }

        /// <summary>Polynomial smooth maximum: max(a, b) once they are <paramref name="k"/> apart, rounded between.</summary>
        public static float SmoothMax(float a, float b, float k)
        {
            float h = Math.Max(k - Math.Abs(a - b), 0f) / k;
            return Math.Max(a, b) + h * h * k * 0.25f;
        }

        /// <summary><see cref="SmoothMax"/>(a, b, k) less b, given <paramref name="gap"/> = a - b: exactly 0 once a is k or more below b.</summary>
        public static float SmoothMaxExcess(float gap, float k)
        {
            float h = Math.Max(k - Math.Abs(gap), 0f) / k;
            return Math.Max(gap, 0f) + h * h * k * 0.25f;
        }
    }
}
