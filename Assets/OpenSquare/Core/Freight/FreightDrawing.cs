using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What the freight tools (#1363) work out while the player draws, Unity-free: the stretch from the press to the pointer
    /// in whole positions, the line of a yard that runs on from other track, rectangles that lie against their neighbours,
    /// and which handle of a place is held. Whether it may be built is the checks' to say (<c>FreightQueries</c>).
    /// </summary>
    public static class FreightDrawing
    {
        /// <summary>How near an end or an edge must be to something it can lie against to jump there, metres.</summary>
        public const float SnapReach = 3f;

        /// <summary>The least length of what is shown before a drag, metres.</summary>
        public const float LeastGhost = 10f;

        /// <summary>Widths and depths go in steps of this, metres.</summary>
        public const float WidthStep = 0.5f;

        /// <summary>Positions no longer than this (a dock door) are always whole, metres.</summary>
        public const float SmallPosition = 6f;

        /// <summary>The side of an area store before it is dragged to a size, metres.</summary>
        public const float StoreSide = 20f;

        // ---- stretches ----------------------------------------------------------------------

        /// <summary>How long a place is before it is dragged: one position, never less than its kind may be.</summary>
        public static float GhostLength(PlaceRule rule) => rule == null ? LeastGhost : math.max(LeastGhost, math.max(rule.MinLength, rule.MetresPerPosition));

        /// <summary>The room for places on a track: all of it but the metres its points need.</summary>
        public static float2 Room(PlatformTrack track)
        {
            if (track == null) return float2.zero;
            float from = track.StartJunction ? math.min(track.StartClear, track.Length) : 0f;
            return new float2(from, math.max(from, track.Length - (track.EndJunction ? track.EndClear : 0f)));
        }

        /// <summary>The place shown before a drag, with its middle at <paramref name="along"/>: kept in the room, against a neighbour's end that is near.</summary>
        public static float2 Ghost(float along, PlaceRule rule, float2 room, IReadOnlyList<float> marks)
        {
            float length = GhostLength(rule), from = math.round(along - length / 2f);
            if (Near(from, marks, room, out float mark)) from = mark;
            else if (Near(from + length, marks, room, out mark)) from = mark - length;
            return Keep(from, from + length, room);
        }

        /// <summary>The stretch dragged from <paramref name="anchor"/> to <paramref name="along"/>: at least as long as the kind may be, in whole positions where it nearly is.</summary>
        public static float2 Stretch(float anchor, float along, PlaceRule rule, float2 room, IReadOnlyList<float> marks)
        {
            float start = math.clamp(anchor, room.x, math.max(room.x, room.y));
            start = Near(start, marks, room, out float mark) ? mark : math.round(start);
            float end = Reach(start, along, along >= anchor, rule, room, marks);
            return Keep(math.min(start, end), math.max(start, end), room);
        }

        /// <summary>
        /// Where the moving end of a stretch comes to: on a neighbour's end or the end of the room when near, else in whole
        /// positions when nearly so, else in whole metres; never nearer to the fixed end than the kind's least length.
        /// </summary>
        public static float Reach(float fixedEnd, float along, bool forward, PlaceRule rule, float2 room, IReadOnlyList<float> marks)
        {
            float sign = forward ? 1f : -1f, least = math.max(1f, rule?.MinLength ?? 1f), position = rule?.MetresPerPosition ?? 0f;
            bool small = position > 0f && position <= SmallPosition;
            float to = math.clamp(along, room.x, math.max(room.x, room.y));
            float length;
            if (!small && Near(to, marks, room, out float mark))
            {
                length = (mark - fixedEnd) * sign;
            }
            else
            {
                length = math.round((to - fixedEnd) * sign);
                float whole = position > 0f ? math.max(1f, math.round(length / position)) * position : 0f;
                if (small || (whole > 0f && math.abs(whole - length) <= SnapReach)) length = whole;
            }

            if (length < least) length = small ? math.ceil(least / position - 1e-3f) * position : least;
            return fixedEnd + sign * length;
        }

        /// <summary>The stretch of a built place with one end dragged; the other stays.</summary>
        public static float2 Resize(float from, float to, PlatformHandle handle, float along, PlaceRule rule, float2 room, IReadOnlyList<float> marks) => handle switch
        {
            PlatformHandle.Start => new float2(math.max(room.x, Reach(to, along, false, rule, room, marks)), to),
            PlatformHandle.End => new float2(from, math.min(room.y, Reach(from, along, true, rule, room, marks))),
            _ => new float2(from, to),
        };

        // Moved back into the room whole, cut to it when longer.
        static float2 Keep(float from, float to, float2 room)
        {
            float length = math.min(to - from, math.max(0f, room.y - room.x));
            from = math.clamp(from, room.x, room.y - length);
            return new float2(from, from + length);
        }

        static bool Near(float at, IReadOnlyList<float> marks, float2 room, out float mark)
        {
            float best = SnapReach, found = 0f;
            bool any = false;
            void Try(float m)
            {
                float off = math.abs(m - at);
                if (off > best || m < room.x - 0.01f || m > room.y + 0.01f) return;
                best = off;
                found = m;
                any = true;
            }

            Try(room.x);
            Try(room.y);
            for (int i = 0; marks != null && i < marks.Count; i++) Try(marks[i]);
            mark = found;
            return any;
        }

        /// <summary>A width or depth in steps, no wider than a step over the kind's widest; one too narrow is let through, for the cursor to say so.</summary>
        public static float SnapWidth(float width, PlaceRule rule)
        {
            float widest = (rule == null || !(rule.WidestWidth > 0f) || !math.isfinite(rule.WidestWidth) ? 100f : rule.WidestWidth) + WidthStep;
            return math.clamp(math.round((math.isfinite(width) ? width : 0f) / WidthStep) * WidthStep, 2f, widest);
        }

        /// <summary>The width a kind starts at: what it should have.</summary>
        public static float StartWidth(PlaceRule rule) => rule == null || !math.isfinite(rule.Width.Preferred) || rule.Width.Preferred <= 0f ? 10f : rule.Width.Preferred;

        /// <summary>
        /// The handle of a place beside a track under the pointer, <paramref name="along"/> metres along it and
        /// <paramref name="across"/> to its side: one over both sides of its track (<paramref name="side"/> 0) has a width handle on each.
        /// </summary>
        public static PlatformHandle HandleAt(float along, float across, float from, float to, int side, float edge, float width) => side == 0
            ? PlatformDrawing.HandleAt(along, math.abs(across), from, to, 0f, width / 2f)
            : PlatformDrawing.HandleAt(along, across, from, to, edge, width);

        /// <summary>The handle of a place on the ground under the pointer: its front stays where it is.</summary>
        public static PlatformHandle HandleAt(in Rect2 ground, float2 p)
        {
            float2 local = FromFrontLeft(ground, p);
            return PlatformDrawing.HandleAt(local.x, local.y, 0f, ground.HalfSize.x * 2f, 0f, ground.HalfSize.y * 2f);
        }

        /// <summary>A point as metres along a rectangle's front from its left end, and back from it.</summary>
        public static float2 FromFrontLeft(in Rect2 ground, float2 p)
        {
            float2 left = ground.Centre + ground.Forward * ground.HalfSize.y - ground.Right * ground.HalfSize.x;
            return new float2(math.dot(p - left, ground.Right), math.dot(left - p, ground.Forward));
        }

        // ---- yards --------------------------------------------------------------------------

        /// <summary>
        /// The far end of a yard's first track: in line with the track it runs on from when the pointer is near that line,
        /// and whole metres from the start.
        /// </summary>
        /// <param name="along">The way the track at the start points, or zero.</param>
        public static float2 FarEnd(float2 start, float2 pointer, float2 along)
        {
            float2 d = pointer - start;
            if (math.lengthsq(along) > 0.5f)
            {
                float ahead = math.dot(d, along);
                if (ahead > 0f && math.length(d - along * ahead) <= math.max(SnapReach, ahead * 0.03f)) d = along * ahead;
            }

            float length = math.length(d);
            return length < 1f ? pointer : start + d / length * math.round(length);
        }

        /// <summary>
        /// The point that bends a yard's first track from a to d, so that it leaves along <paramref name="leaving"/> and
        /// comes in against <paramref name="arriving"/> (each the way the track there points towards the new one, or zero):
        /// straight when neither is given.
        /// </summary>
        public static float2 Control(float2 a, float2 d, float2 leaving, float2 arriving)
        {
            float2 middle = (a + d) / 2f, line = d - a;
            float length = math.length(line);
            bool starts = math.lengthsq(leaving) > 0.5f, ends = math.lengthsq(arriving) > 0.5f;
            if (length < 1f || (!starts && !ends)) return middle;
            if (starts && ends)
            {
                // Where the two lines meet, when that lies ahead of both.
                float cross = leaving.x * arriving.y - leaving.y * arriving.x;
                if (math.abs(cross) > 0.01f)
                {
                    float s = (line.x * arriving.y - line.y * arriving.x) / cross, t = (line.x * leaving.y - line.y * leaving.x) / cross;
                    if (s > 0f && t > 0f && s < 2f * length && t < 2f * length) return a + leaving * s;
                }
            }

            float2 from = starts ? a : d, way = starts ? leaving : arriving, straight = (starts ? line : -line) / length;
            float cos = math.dot(way, straight);
            return cos <= 0.1f ? middle : from + way * (length / (2f * math.max(0.5f, cos)));
        }

        // ---- rectangles ---------------------------------------------------------------------

        /// <summary>The rectangle between two opposite corners, looking along <paramref name="forward"/>.</summary>
        public static Rect2 Between(float2 a, float2 b, float2 forward)
        {
            var right = new float2(forward.y, -forward.x);
            float2 d = b - a;
            return new Rect2((a + b) / 2f, forward, new float2(math.abs(math.dot(d, right)), math.abs(math.dot(d, forward))) / 2f);
        }

        /// <summary>A corner being dragged: against the edges of what lies near and the same way, else whole metres from the corner it started at.</summary>
        public static float2 SnapCorner(float2 p, float2 forward, IReadOnlyList<Rect2> near, float2? from = null)
        {
            float2 move = float2.zero;
            for (int i = 0; i < 2; i++)
            {
                float2 axis = i == 0 ? new float2(forward.y, -forward.x) : forward;
                float at = math.dot(p, axis);
                if (NearEdge(p, axis, near, out float edge)) move += axis * (edge - at);
                else if (from is float2 start) move += axis * (math.dot(start, axis) + math.round(at - math.dot(start, axis)) - at);
            }

            return p + move;
        }

        /// <summary>A rectangle of a fixed size moved so that it lies against what is near and the same way.</summary>
        public static Rect2 SnapRect(Rect2 r, IReadOnlyList<Rect2> near)
        {
            float2 move = float2.zero;
            for (int i = 0; i < 2; i++)
            {
                float2 axis = i == 0 ? r.Right : r.Forward;
                float half = i == 0 ? r.HalfSize.x : r.HalfSize.y, best = float.PositiveInfinity;
                for (int side = -1; side <= 1; side += 2)
                {
                    float2 p = r.Centre + axis * (half * side);
                    float at = math.dot(p, axis);
                    if (NearEdge(p, axis, near, out float edge) && math.abs(edge - at) < math.abs(best)) best = edge - at;
                }

                if (math.isfinite(best)) move += axis * best;
            }

            return new Rect2(r.Centre + move, r.Forward, r.HalfSize);
        }

        // The nearest edge across an axis, of the rectangles that lie the same way and reach nearly as far as the point.
        static bool NearEdge(float2 p, float2 axis, IReadOnlyList<Rect2> near, out float edge)
        {
            edge = 0f;
            float best = SnapReach, at = math.dot(p, axis);
            bool any = false;
            for (int i = 0; near != null && i < near.Count; i++)
            {
                Rect2 r = near[i];
                bool along = math.abs(math.dot(r.Forward, axis)) > 0.999f;
                if ((!along && math.abs(math.dot(r.Right, axis)) < 0.999f) || !r.Contains(p, StoreSide)) continue;
                float middle = math.dot(r.Centre, axis), half = along ? r.HalfSize.y : r.HalfSize.x;
                for (int side = -1; side <= 1; side += 2)
                {
                    float e = middle + side * half;
                    if (math.abs(e - at) > best) continue;
                    best = math.abs(e - at);
                    edge = e;
                    any = true;
                }
            }

            return any;
        }

        /// <summary>The yaw a direction on the map looks along, degrees, from -180 to 180.</summary>
        public static float YawOf(float2 forward) => math.degrees(math.atan2(forward.x, forward.y));

        /// <summary>A direction turned by some degrees, the way a yaw grows.</summary>
        public static float2 Turned(float2 forward, float degrees)
        {
            float a = math.radians(degrees), s = math.sin(a), c = math.cos(a);
            return new float2(forward.x * c + forward.y * s, forward.y * c - forward.x * s);
        }

        // ---- colours ------------------------------------------------------------------------

        /// <summary>The colour a role is shown in, in a palette: each role's its own.</summary>
        public static Rgb ColourOf(ColourPalette palette, FreightTrackRole role) => role switch
        {
            FreightTrackRole.Arrival => ColourPalettes.Series(palette, 0),
            FreightTrackRole.Departure => ColourPalettes.Series(palette, 1),
            FreightTrackRole.Loading => ColourPalettes.Series(palette, 2),
            FreightTrackRole.Hump => ColourPalettes.Series(palette, 3),
            FreightTrackRole.Siding => ColourPalettes.Series(palette, 4),
            FreightTrackRole.Bowl => ColourPalettes.Series(palette, 5),
            FreightTrackRole.Holding => ColourPalettes.Series(palette, 6),
            FreightTrackRole.Loop => ColourPalettes.Series(palette, 7),
            _ => ColourPalettes.View(palette, ViewTone.Neutral),
        };
    }
}
