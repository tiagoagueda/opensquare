using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Disasters
{
    /// <summary>How a point of a road or track stands on ground that moves (<see cref="GroundReach"/>).</summary>
    public struct GroundPoint
    {
        /// <summary>How far the ground there moved, metres: up positive.</summary>
        public float ChangeM;

        /// <summary>In a tunnel: the ground there was over its roof before, metres (negative when the roof stands out of it). NaN when it is in no tunnel.</summary>
        public float CoverM;

        /// <summary>On a bridge or viaduct: the ground was this far under its deck before, metres. NaN when it lies on the ground.</summary>
        public float ClearanceM;

        /// <summary>On a bridge or viaduct: a pier or an abutment stands here.</summary>
        public bool Support;

        /// <summary>On the ground.</summary>
        public static GroundPoint OnGround(float changeM) => new GroundPoint { ChangeM = changeM, CoverM = float.NaN, ClearanceM = float.NaN };

        /// <summary>In a tunnel under <paramref name="coverM"/> of ground.</summary>
        public static GroundPoint InTunnel(float changeM, float coverM) => new GroundPoint { ChangeM = changeM, CoverM = coverM, ClearanceM = float.NaN };

        /// <summary>On a deck <paramref name="clearanceM"/> above the ground.</summary>
        public static GroundPoint OnDeck(float changeM, float clearanceM, bool support) =>
            new GroundPoint { ChangeM = changeM, CoverM = float.NaN, ClearanceM = clearanceM, Support = support };
    }

    /// <summary>
    /// Whether a change of the surface reaches what is not on it (#1818): a tunnel keeps still under a slide's debris or a
    /// lava flow, and is broken by a crater or a scar that comes down to its roof; a bridge's deck does not rise with the
    /// ground under it, and falls when a support sinks or the ground reaches it. Pure, the same on every machine.
    /// </summary>
    public static class GroundReach
    {
        /// <summary>
        /// Ground over a tunnel's roof, metres, from which what happens at the surface leaves it alone. A tunnel under less
        /// (a mouth, one dug from the street) goes with the ground as a road does. A rounded game value.
        /// </summary>
        public const float ShallowCoverM = 4f;

        /// <summary>Whether a tunnel under this much ground is left in place, once the surface has changed by so much.</summary>
        public static bool Spares(float coverM, float changeM) => coverM + Math.Min(0f, changeM) >= ShallowCoverM;

        /// <summary>Whether ground cut down so far breaks a line in a trench so deep. Ground laid over it never does.</summary>
        public static bool CutsTrench(float changeM, float trenchM) => trenchM > 0f && -changeM >= trenchM;

        static bool OnDeck(in GroundPoint p) => !float.IsNaN(p.ClearanceM);

        /// <summary>Whether the point keeps its height whatever the ground does: deep in a tunnel, or on a deck.</summary>
        public static bool Held(in GroundPoint p) => OnDeck(p) || (!float.IsNaN(p.CoverM) && Spares(p.CoverM, p.ChangeM));

        /// <summary>How far the road there rises or sinks with the ground, metres.</summary>
        public static float Lift(in GroundPoint p) => Held(p) ? 0f : p.ChangeM;

        /// <summary>How far the ground moved as far as the road there feels it, metres (its size).</summary>
        public static float Strain(in GroundPoint p)
        {
            if (!OnDeck(p)) return Math.Abs(Lift(p));
            if (p.ChangeM > 0f) return p.ChangeM >= p.ClearanceM ? p.ChangeM : 0f; // the ground comes up to the deck
            return p.Support ? -p.ChangeM : 0f;
        }

        /// <summary>
        /// The stretches of a wrecked road or track that the ground broke, from its points at equal steps along it: the steps
        /// beside the points that moved, and of a deck all that hangs between the supports next to them. Null when none moved.
        /// </summary>
        public static LengthSpans Broken(IReadOnlyList<GroundPoint> points)
        {
            float most = 0f;
            for (int k = 0; k < points.Count; k++) most = Math.Max(most, Strain(points[k]));
            if (!(most > 0f) || points.Count < 2) return null;
            float from = Math.Min(GroundMoveRules.RoadUnevenM, most / 2f);
            int steps = points.Count - 1;
            var spans = new LengthSpans();
            for (int k = 0; k <= steps; k++)
            {
                if (Strain(points[k]) < from) continue;
                int first = Math.Max(0, k - 1), last = Math.Min(steps, k + 1);
                if (OnDeck(points[k]))
                {
                    while (first > 0 && OnDeck(points[first]) && !points[first].Support) first--;
                    while (last < steps && OnDeck(points[last]) && !points[last].Support) last++;
                }

                spans.Add(first / (float)steps, last / (float)steps);
            }

            return spans;
        }

        /// <summary>The move of a stretch of road or track with these points along it.</summary>
        public static GroundMove Move(IReadOnlyList<GroundPoint> points)
        {
            var m = new GroundMove();
            if (points == null || points.Count == 0) return m;
            float sum = 0f, lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < points.Count; i++)
            {
                float lift = Lift(points[i]);
                sum += lift;
                lo = Math.Min(lo, lift);
                hi = Math.Max(hi, lift);
                m.MaxAbs = Math.Max(m.MaxAbs, Strain(points[i]));
            }

            m.Mean = sum / points.Count;
            m.Uneven = hi - lo;
            return m;
        }
    }

    /// <summary>
    /// The strongest a blow is along a road, a track or a line, and how much of it is hit (#1818), looked at every
    /// <see cref="StepM"/> metres and at both ends.
    /// </summary>
    public struct LengthHit
    {
        /// <summary>Metres between the points looked at, at most.</summary>
        public const float StepM = 20f;

        /// <summary>Most steps along one thing, however long.</summary>
        public const int MaxSteps = 1000;

        /// <summary>The strongest blow at any point, thousandths; 0 when none reaches it.</summary>
        public int Strongest;

        /// <summary>Where along it that is, 0 to 1 (the middle of the first stretch hit so hard).</summary>
        public float At;

        /// <summary>The share of it the blow reaches, 0 to 1.</summary>
        public float Share;

        /// <summary>The stretches it reaches; null when <see cref="None"/>.</summary>
        public LengthSpans Reached;

        public readonly bool None => Strongest <= 0;

        /// <summary>Steps along a thing this long: at least two, so that its middle is always looked at.</summary>
        public static int Steps(float lengthM)
        {
            if (!(lengthM > 0f)) return 2;
            int n = (int)Math.Min(MaxSteps, Math.Ceiling(lengthM / StepM));
            return Math.Max(2, n + (n & 1));
        }

        /// <summary>
        /// Looks along a thing of <paramref name="lengthM"/> metres: <paramref name="blowAt"/> gives the blow at a share of
        /// its length, thousandths. A step counts as hit when the blow is <paramref name="from"/> or more at one of its ends.
        /// </summary>
        public static LengthHit Along(float lengthM, Func<float, int> blowAt, int from = 1)
        {
            var hit = new LengthHit();
            int steps = Steps(lengthM), first = 0, last = 0, reached = 0;
            bool before = false;
            for (int k = 0; k <= steps; k++)
            {
                int blow = blowAt(k / (float)steps);
                if (blow > hit.Strongest)
                {
                    hit.Strongest = blow;
                    first = last = k;
                }
                else if (blow > 0 && blow == hit.Strongest && last == k - 1)
                {
                    last = k;
                }

                bool now = blow >= from && blow > 0;
                if (k > 0 && (now || before))
                {
                    reached++;
                    (hit.Reached ??= new LengthSpans()).Add((k - 1) / (float)steps, k / (float)steps);
                }

                before = now;
            }

            if (hit.None) return hit;
            int at = (first + last) / 2;
            hit.At = at / (float)steps;
            // A blow too weak to count anywhere still reaches one step.
            hit.Share = Math.Max(1, reached) / (float)steps;
            if (hit.Reached == null)
            {
                int step = Math.Min(at, steps - 1);
                hit.Reached = new LengthSpans();
                hit.Reached.Add(step / (float)steps, (step + 1) / (float)steps);
            }

            return hit;
        }
    }
}
