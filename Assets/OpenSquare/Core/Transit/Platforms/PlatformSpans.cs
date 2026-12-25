using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>Where a platform's stretch goes when its segment is split (#1388): onto one piece, clipped when it straddled the cut.</summary>
    public readonly struct SplitSpan
    {
        /// <summary>The stretch lies on the piece from the old start to the cut (else on the piece from the cut to the old end).</summary>
        public readonly bool OnLeft;
        /// <summary>Metres along that piece.</summary>
        public readonly float From, To;
        /// <summary>The cut fell inside the stretch: the shorter part was lost (the track editor refuses such a cut; only a cut no guard covers clips).</summary>
        public readonly bool Clipped;

        public SplitSpan(bool onLeft, float from, float to, bool clipped)
        {
            OnLeft = onLeft;
            From = from;
            To = to;
            Clipped = clipped;
        }
    }

    /// <summary>
    /// A platform's ends kept through track edits (#1388), as bridge spans are: metres along the segment, moved onto the
    /// pieces of a split and onto the segment two are joined into. Lengths of the new pieces scale the stretch, so a piece
    /// whose node was lowered to the ground (and grew a few centimetres) still holds it end to end. Unity-free.
    /// </summary>
    public static class PlatformSpans
    {
        /// <summary>
        /// The stretch <paramref name="from"/>–<paramref name="to"/> of a segment <paramref name="oldLength"/> long split
        /// <paramref name="at"/> metres from its start into pieces <paramref name="leftLength"/> and
        /// <paramref name="rightLength"/> long. A straddling stretch keeps its longer part.
        /// </summary>
        public static SplitSpan Split(float from, float to, float at, float oldLength, float leftLength, float rightLength)
        {
            float lo = math.min(from, to), hi = math.max(from, to);
            at = math.clamp(at, 0f, oldLength);
            float leftScale = at > 1e-4f ? leftLength / at : 1f;
            float rightRun = oldLength - at;
            float rightScale = rightRun > 1e-4f ? rightLength / rightRun : 1f;
            bool clipped = lo < at - 1e-3f && hi > at + 1e-3f;
            bool left = clipped ? at - lo >= hi - at : hi <= at + 1e-3f;
            if (left)
            {
                float a = lo * leftScale, b = math.min(hi, at) * leftScale;
                return new SplitSpan(true, math.clamp(a, 0f, leftLength), math.clamp(b, 0f, leftLength), clipped);
            }

            float c = (math.max(lo, at) - at) * rightScale, d = (hi - at) * rightScale;
            return new SplitSpan(false, math.clamp(c, 0f, rightLength), math.clamp(d, 0f, rightLength), clipped);
        }

        /// <summary>The stretch measured from the other end of a segment <paramref name="length"/> long (its side flips too).</summary>
        public static float2 Reverse(float from, float to, float length) => new float2(length - math.max(from, to), length - math.min(from, to));

        /// <summary>
        /// The stretch <paramref name="from"/>–<paramref name="to"/> of the track <paramref name="old"/> seen on the track
        /// laid in its place, <paramref name="laid"/> (#1553: several pieces laid again as one segment, or one as several):
        /// both ends square across onto it, metres from its start, the lower first. <paramref name="reversed"/> says the new
        /// track runs the other way there, so what stands right of the old one stands left of it.
        /// </summary>
        public static float2 Onto(in Bezier3 old, float from, float to, in Bezier3 laid, out bool reversed)
        {
            var was = new ArcLength(old);
            var now = new ArcLength(laid);
            float a = now.DistanceAt(laid.ClosestT(old.Position(was.TAt(from)), 64));
            float b = now.DistanceAt(laid.ClosestT(old.Position(was.TAt(to)), 64));
            float middle = was.TAt((from + to) * 0.5f);
            float2 along = laid.Direction(laid.ClosestT(old.Position(middle), 64)).xz;
            reversed = math.dot(old.Direction(middle).xz, along) < 0f;
            return new float2(math.min(a, b), math.max(a, b));
        }

        /// <summary>
        /// The stretch on the segment two are joined into: <paramref name="firstLength"/> of the first (run backwards when
        /// <paramref name="firstReversed"/>) then <paramref name="secondLength"/> of the second, together
        /// <paramref name="joinedLength"/> long. <paramref name="side"/> is multiplied by −1 when the stretch's own piece
        /// ran the other way.
        /// </summary>
        public static float2 Join(float from, float to, bool onFirst, bool firstReversed, bool secondReversed,
            float firstLength, float secondLength, float joinedLength, ref int side)
        {
            bool reversed = onFirst ? firstReversed : secondReversed;
            float own = onFirst ? firstLength : secondLength;
            float2 span = reversed ? Reverse(from, to, own) : new float2(math.min(from, to), math.max(from, to));
            if (reversed) side = -side;
            if (!onFirst) span += firstLength;
            float total = firstLength + secondLength;
            float scale = total > 1e-4f ? joinedLength / total : 1f;
            return math.clamp(span * scale, 0f, joinedLength);
        }
    }
}
