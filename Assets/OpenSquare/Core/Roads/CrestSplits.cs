using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where a long road on the ground is cut in pieces so that its curve stays near the ground (#1345). One cubic has
    /// room for a hill and a dip at most (<see cref="SurfaceFit"/>): over more, what goes by the curve (overhead wires,
    /// the slope a tram climbs, the height a bridge clears) was metres over or under the road. Free of Unity.
    /// </summary>
    public static class CrestSplits
    {
        /// <summary>A road whose one curve stays this near the ground is left whole, and so near does each piece of one that is cut, metres.</summary>
        public const float Tolerance = 2f;

        /// <summary>The shortest piece a road is cut into, metres: a stop still fits on it.</summary>
        public const float ShortestPiece = 60f;

        /// <summary>How many places along a road are looked at for a cut, at most.</summary>
        const int MostPlaces = 160;

        /// <summary>The ground's slope at a cut is read over this many metres to each side.</summary>
        const float SlopeReach = 12f;

        /// <summary>
        /// The pieces, in order, that <paramref name="curve"/> is cut into to stay within <see cref="Tolerance"/> of
        /// <paramref name="profile"/>, the ground at even steps of its parameter: as few as do, meeting at the ground's height
        /// and at one slope, none steeper than the ground's steepest step. On ground where no such pieces keep so near, twice
        /// as far is allowed, and so on while it is nearer than the one curve. Null when it is to stay whole: it is near enough
        /// already, too short, or no pieces are any better.
        /// </summary>
        /// <param name="maxGrade">The steepest a piece may be, as a fraction, however steep the ground: a track's limit.</param>
        /// <param name="cuts">Where it is cut, in its parameter: one fewer than the pieces.</param>
        public static List<Bezier3> Pieces(in Bezier3 curve, float3[] profile, float maxGrade, out List<float> cuts)
        {
            cuts = null;
            int last = profile == null ? 0 : profile.Length - 1;
            if (last < 2) return null;
            var along = new float[last + 1];
            float steepest = 0f;
            for (int k = 1; k <= last; k++)
            {
                float run = math.distance(profile[k].xz, profile[k - 1].xz);
                along[k] = along[k - 1] + run;
                if (run > 0.01f) steepest = math.max(steepest, math.abs(profile[k].y - profile[k - 1].y) / run);
            }

            if (along[last] < 2f * ShortestPiece) return null;
            float whole = Gap(curve, profile, 0, last, float.PositiveInfinity);
            if (!(whole > Tolerance)) return null;

            // The places it may be cut at, evenly along it, with the ground's slope there.
            float step = math.max(ShortestPiece / 6f, along[last] / MostPlaces);
            var places = new List<int> { 0 };
            for (int k = 1; k < last; k++)
            {
                if (along[k] - along[places[places.Count - 1]] >= step) places.Add(k);
            }

            places.Add(last);
            int n = places.Count;
            var slope = new float[n];
            for (int i = 1; i < n - 1; i++) slope[i] = SlopeAt(profile, along, places[i]);

            for (float near = Tolerance; near < whole; near *= 2f)
            {
                List<Bezier3> pieces = Fewest(curve, profile, along, places, slope, near, math.min(steepest, maxGrade), out cuts);
                if (pieces != null) return pieces;
            }

            return null;
        }

        /// <summary>The fewest pieces from place to place that stay within <paramref name="near"/> metres of the ground, or null.</summary>
        static List<Bezier3> Fewest(in Bezier3 curve, float3[] profile, float[] along, List<int> places, float[] slope, float near, float steepest, out List<float> cuts)
        {
            cuts = null;
            int last = profile.Length - 1, n = places.Count;

            // The fewest to each place, and of as few the ones nearest the ground.
            var count = new int[n];
            var worst = new float[n];
            var from = new int[n];
            var piece = new Bezier3[n];
            for (int j = 1; j < n; j++)
            {
                count[j] = int.MaxValue;
                for (int i = 0; i < j; i++)
                {
                    if (count[i] == int.MaxValue || along[places[j]] - along[places[i]] < ShortestPiece || count[i] + 1 > count[j]) continue;
                    Bezier3 cut = Fitted(curve, profile, places[i], places[j], i == 0 ? float.NaN : slope[i], j == n - 1 ? float.NaN : slope[j]);
                    float gap = Gap(cut, profile, places[i], places[j], near);
                    if (gap > near || SteeperThan(cut, steepest)) continue;
                    gap = math.max(gap, worst[i]);
                    if (count[i] + 1 == count[j] && gap >= worst[j]) continue;
                    count[j] = count[i] + 1;
                    worst[j] = gap;
                    from[j] = i;
                    piece[j] = cut;
                }
            }

            if (count[n - 1] == int.MaxValue || count[n - 1] < 2) return null;
            var pieces = new List<Bezier3>();
            cuts = new List<float>();
            for (int j = n - 1; j > 0; j = from[j])
            {
                pieces.Add(piece[j]);
                if (from[j] > 0) cuts.Add(places[from[j]] / (float)last);
            }

            pieces.Reverse();
            cuts.Reverse();
            return pieces;
        }

        /// <summary>The curve from one profile point to another, its ends at their heights and, where given (not NaN), at these slopes.</summary>
        static Bezier3 Fitted(in Bezier3 curve, float3[] profile, int first, int end, float slopeIn, float slopeOut)
        {
            int last = profile.Length - 1, steps = end - first;
            Bezier3 c = curve.Sub(first / (float)last, end / (float)last);
            float start = c.A.y = profile[first].y, finish = c.D.y = profile[end].y;

            // How far each inner control point is over the end it belongs to: by the slope there, or by least squares.
            bool fixB = !float.IsNaN(slopeIn), fixC = !float.IsNaN(slopeOut);
            float b = fixB ? slopeIn * math.distance(c.A.xz, c.B.xz) : 0f;
            float d = fixC ? -slopeOut * math.distance(c.C.xz, c.D.xz) : 0f;
            float aa = 1e-4f, ab = 0f, bb = 1e-4f, ay = 0f, by = 0f;
            for (int k = 1; k < steps && !(fixB && fixC); k++)
            {
                float t = k / (float)steps, u = 1f - t;
                float p = 3f * u * u * t, q = 3f * u * t * t;
                float off = profile[first + k].y - start * (u * u * u + p) - finish * (t * t * t + q) - p * b - q * d;
                aa += p * p;
                ab += p * q;
                bb += q * q;
                ay += p * off;
                by += q * off;
            }

            if (!fixB && !fixC)
            {
                float det = aa * bb - ab * ab;
                b = (ay * bb - by * ab) / det;
                d = (by * aa - ay * ab) / det;
            }
            else if (!fixB) b = ay / aa;
            else if (!fixC) d = by / bb;

            c.B.y = start + b;
            c.C.y = finish + d;
            return c;
        }

        /// <summary>The most a curve leaves the profile between two of its points, metres; past <paramref name="enough"/>, how far past does not matter.</summary>
        static float Gap(in Bezier3 piece, float3[] profile, int first, int end, float enough)
        {
            float worst = 0f;
            for (int k = first + 1; k < end && worst <= enough; k++)
            {
                worst = math.max(worst, math.abs(piece.Position((k - first) / (float)(end - first)).y - profile[k].y));
            }

            return worst;
        }

        static bool SteeperThan(in Bezier3 piece, float grade)
        {
            const int Samples = 16;
            for (int i = 0; i <= Samples; i++)
            {
                float3 d = piece.Derivative(i / (float)Samples);
                if (math.abs(d.y) > (grade + ImportGores.GradeSlack) * math.length(d.xz)) return true;
            }

            return false;
        }

        static float SlopeAt(float3[] profile, float[] along, int at)
        {
            int a = at - 1, b = at + 1;
            while (a > 0 && along[at] - along[a] < SlopeReach) a--;
            while (b < profile.Length - 1 && along[b] - along[at] < SlopeReach) b++;
            return (profile[b].y - profile[a].y) / math.max(along[b] - along[a], 1e-3f);
        }
    }
}
