using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// A path drawn freehand (issue #701; docs/ROADS.md, "Free paths"): the pointer's trail evened out
    /// and turned into smooth curves joined end to end, each short and bending gently enough to be one
    /// piece of path. Unity-free.
    /// </summary>
    public static class FreePaths
    {
        /// <summary>How far apart the trail's points are kept, metres.</summary>
        public const float Spacing = 2f;

        /// <summary>The longest piece, metres, and the most one turns, degrees.</summary>
        public const float MaxPiece = 60f, MaxTurn = 60f;

        /// <summary>The shortest piece, metres: well past the reach at which two ends would become one node.</summary>
        public const float MinPiece = 16f;

        /// <summary>The longest path of one stroke, metres, and the most pieces it may take.</summary>
        public const float MaxLength = 1000f;
        public const int MaxPieces = 64;

        /// <summary>How far a curve may lie from the evened trail, metres.</summary>
        public const float Tolerance = 0.75f;

        /// <summary>Adds the pointer's place to a trail when it has gone far enough: points <see cref="Spacing"/> apart, none past <see cref="MaxLength"/>. Returns whether it added any.</summary>
        public static bool Extend(List<float2> trail, float2 to)
        {
            if (trail.Count == 0)
            {
                trail.Add(to);
                return true;
            }

            bool added = false;
            while (trail.Count * Spacing < MaxLength)
            {
                float2 last = trail[trail.Count - 1];
                float gap = math.distance(last, to);
                if (gap < Spacing) break;
                trail.Add(last + (to - last) * (Spacing / gap)); // a quick stroke leaves gaps: filled in
                added = true;
            }

            return added;
        }

        /// <summary>
        /// The curves of a trail, end to end, level at height 0 (the ground is found as each is built):
        /// they start and end where it did and share their direction at each join. Empty when the trail
        /// is shorter than <see cref="MinPiece"/>.
        /// </summary>
        public static List<Bezier3> Fit(IReadOnlyList<float2> trail)
        {
            var pieces = new List<Bezier3>();
            float2[] line = Evened(trail);
            if (line.Length < 2) return pieces;
            int last = line.Length - 1;
            float spacing = math.distance(line[0], line[1]);
            if (last * spacing < MinPiece) return pieces;
            int fewest = math.max(1, (int)math.ceil(MinPiece / spacing)), most = math.max(fewest, (int)math.floor(MaxPiece / spacing));
            for (int from = 0; from < last;)
            {
                // As far as one curve follows the trail; what is left after it is a piece of its own, or none.
                int best = math.min(last, from + fewest);
                for (int to = best; to <= math.min(last, from + most); to++)
                {
                    if (!Follows(line, from, to, spacing)) break;
                    best = to;
                }

                int left = last - best;
                if (left > 0 && left < fewest) best = last - from < 2 * fewest ? last : last - fewest;
                pieces.Add(Curve(line, from, best, spacing));
                from = best;
            }

            return pieces;
        }

        /// <summary>The length of curves laid end to end, metres.</summary>
        public static float LengthOf(IReadOnlyList<Bezier3> pieces)
        {
            float length = 0f;
            foreach (Bezier3 piece in pieces) length += piece.Length();
            return length;
        }

        /// <summary>The trail at even distances, near <see cref="Spacing"/>, with the hand's shake taken out; its ends stay.</summary>
        static float2[] Evened(IReadOnlyList<float2> trail)
        {
            if (trail == null || trail.Count < 2) return Array.Empty<float2>();
            var points = new float2[trail.Count];
            for (int i = 0; i < points.Length; i++) points[i] = trail[i];
            for (int pass = 0; pass < 6; pass++)
            {
                float2 before = points[0];
                for (int i = 1; i < points.Length - 1; i++)
                {
                    float2 here = points[i];
                    points[i] = (before + here * 2f + points[i + 1]) * 0.25f;
                    before = here;
                }
            }

            float length = 0f;
            for (int i = 1; i < points.Length; i++) length += math.distance(points[i - 1], points[i]);
            if (length < 0.01f) return Array.Empty<float2>();
            int steps = math.max(1, (int)math.round(length / Spacing));
            var even = new float2[steps + 1];
            even[0] = points[0];
            even[steps] = points[points.Length - 1];
            float gone = 0f, step = length / steps;
            for (int i = 1, at = 1; i < steps; i++)
            {
                float want = i * step;
                float piece = math.distance(points[at - 1], points[at]);
                while (at < points.Length - 1 && gone + piece < want)
                {
                    gone += piece;
                    at++;
                    piece = math.distance(points[at - 1], points[at]);
                }

                even[i] = math.lerp(points[at - 1], points[at], math.saturate((want - gone) / math.max(1e-6f, piece)));
            }

            return even;
        }

        /// <summary>The trail's direction at one of its points.</summary>
        static float2 Heading(float2[] line, int i) =>
            math.normalizesafe(line[math.min(line.Length - 1, i + 1)] - line[math.max(0, i - 1)], new float2(0f, 1f));

        static Bezier3 Curve(float2[] line, int from, int to, float spacing)
        {
            float third = (to - from) * spacing / 3f;
            float2 a = line[from], d = line[to];
            float2 b = a + Heading(line, from) * third, c = d - Heading(line, to) * third;
            return new Bezier3(new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y), new float3(c.x, 0f, c.y), new float3(d.x, 0f, d.y));
        }

        /// <summary>Whether one curve from a point of the trail to another keeps to it, and turns little enough to be one piece.</summary>
        static bool Follows(float2[] line, int from, int to, float spacing)
        {
            float turned = 0f;
            for (int i = from + 1; i <= to; i++)
            {
                turned += math.degrees(math.acos(math.clamp(math.dot(Heading(line, i - 1), Heading(line, i)), -1f, 1f)));
            }

            if (turned > MaxTurn) return false;
            Bezier3 curve = Curve(line, from, to, spacing);
            for (int i = from + 1; i < to; i++)
            {
                if (math.distance(curve.Position((i - from) / (float)(to - from)).xz, line[i]) > Tolerance) return false;
            }

            return true;
        }
    }
}
