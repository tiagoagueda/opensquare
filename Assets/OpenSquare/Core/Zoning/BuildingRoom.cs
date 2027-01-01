using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Zoning
{
    /// <summary>
    /// The part of a plot a new building may stand on where something near it, dangerous goods (#1728), keeps it off the
    /// rest: found from where the old building stood, which is allowed by itself.
    /// </summary>
    public static class BuildingRoom
    {
        /// <summary>
        /// The room for a building that takes the place of <paramref name="stood"/> on the <paramref name="buildable"/> part
        /// of its plot: what of its ground lies there, let out on each side (towards the street, away from it, then the two
        /// others) as far as <paramref name="allowed"/> says, in quarters of the way. False when that leaves less than
        /// <paramref name="minSide"/> metres one way.
        /// </summary>
        public static bool Largest(in Rect2 buildable, in Rect2 stood, float minSide, Func<Rect2, bool> allowed, out Rect2 room)
        {
            room = default;
            if (!Common(buildable, stood, out Rect2 there) || !allowed(there)) return false;
            float2 middle = Local(buildable, there.Centre), from = middle - there.HalfSize, to = middle + there.HalfSize;
            float2 least = -buildable.HalfSize, most = buildable.HalfSize;
            for (int side = 0; side < 4; side++)
            {
                for (int quarters = 4; quarters > 0; quarters--)
                {
                    float2 a = from, b = to;
                    float share = quarters * 0.25f;
                    if (side == 0) b.y = math.lerp(to.y, most.y, share);
                    else if (side == 1) a.y = math.lerp(from.y, least.y, share);
                    else if (side == 2) a.x = math.lerp(from.x, least.x, share);
                    else b.x = math.lerp(to.x, most.x, share);
                    if (!allowed(Between(buildable, a, b))) continue;
                    from = a;
                    to = b;
                    break;
                }
            }

            room = Between(buildable, from, to);
            return math.min(to.x - from.x, to.y - from.y) >= minSide;
        }

        /// <summary>What two rectangles have in common, in the axes of the first; of one turned the other way, its bounds count. False when nothing.</summary>
        public static bool Common(in Rect2 a, in Rect2 b, out Rect2 common)
        {
            float2 middle = Local(a, b.Centre);
            float2 half = math.abs(new float2(math.dot(b.Right, a.Right), math.dot(b.Right, a.Forward))) * b.HalfSize.x +
                          math.abs(new float2(math.dot(b.Forward, a.Right), math.dot(b.Forward, a.Forward))) * b.HalfSize.y;
            float2 from = math.max(-a.HalfSize, middle - half), to = math.min(a.HalfSize, middle + half);
            common = Between(a, from, to);
            return to.x > from.x && to.y > from.y;
        }

        /// <summary>Whether a footprint lies in the room, a centimetre over the edge or less.</summary>
        public static bool Holds(in Rect2 room, in Rect2 footprint)
        {
            Span<float2> corners = stackalloc float2[4];
            footprint.Corners(corners);
            foreach (float2 c in corners)
            {
                if (!room.Contains(c, 0.01f)) return false;
            }

            return true;
        }

        static float2 Local(in Rect2 r, float2 p) => new float2(math.dot(p - r.Centre, r.Right), math.dot(p - r.Centre, r.Forward));

        static Rect2 Between(in Rect2 axes, float2 from, float2 to) => new Rect2(axes.Point((from + to) * 0.5f), axes.Forward, (to - from) * 0.5f);
    }
}
