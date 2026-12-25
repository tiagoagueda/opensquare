using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The hall of an underground station or stop as it stands round its track or road (#1679): a stretch of that line, and
    /// its walls, floor and roof against it.
    /// </summary>
    public sealed class StationHall
    {
        /// <summary>The running surface through it (rails, road), end wall to end wall, world metres.</summary>
        public Vector3[] Path;

        /// <summary>The inner faces of its side walls, metres to the right of the path (left of it negative).</summary>
        public float Left, Right;

        /// <summary>Its floor and the highest point of its roof, metres above the running surface.</summary>
        public float Floor = -0.3f, Roof = 6f;

        /// <summary>How far a mined cavern's roof rises from its walls; 0 for a box.</summary>
        public float Rise;

        /// <summary>Platforms drawn with the hall, along its walls: how wide (0: none, others draw them), and their height above the running surface.</summary>
        public float PlatformLeft, PlatformRight, PlatformHeight;

        public bool Lit = true;
    }

    /// <summary>
    /// Stations as seen from inside (#1679): halls that overlap become one, each hall takes in the bores that run through it,
    /// those bores leave their lining out there (<see cref="TunnelBore.Gaps"/>), and the hall becomes a room
    /// (<see cref="TunnelBore.Room"/>) with walls, a floor and lamps of its own. Unity-free.
    /// </summary>
    public static class StationRooms
    {
        /// <summary>Room left beside and over a bore's outline, so that its opening cuts the end walls and not a side wall or the roof, metres.</summary>
        public const float Margin = 0.3f;

        /// <summary>Lines this far apart in height are not in the same hall, metres.</summary>
        const float Level = 3f;

        /// <summary>A bore reaching less than this into a hall runs beside it, metres.</summary>
        const float LeastOverlap = 0.3f;

        const float Step = 2f, Wall = 0.5f;

        /// <summary>
        /// The rooms of <paramref name="halls"/>. The <paramref name="bores"/> that run through them, just made and not yet
        /// handed over, get their gaps. Halls no bore runs through are left out: nobody could look into them.
        /// </summary>
        public static List<TunnelBore> Cut(IReadOnlyCollection<TunnelBore> bores, IReadOnlyList<StationHall> halls)
        {
            var rooms = new List<TunnelBore>();
            foreach (StationHall hall in Merged(halls))
            {
                List<(TunnelBore bore, float from, float to)> through = TakeIn(hall, bores);
                if (through.Count == 0) continue;
                foreach ((TunnelBore bore, float from, float to) in through)
                {
                    int had = bore.Gaps?.Length ?? 0;
                    var gaps = new (float From, float To)[had + 1];
                    if (had > 0) Array.Copy(bore.Gaps, gaps, had);
                    gaps[had] = (from, to);
                    bore.Gaps = gaps;
                }

                rooms.Add(Room(hall));
            }

            return rooms;
        }

        static TunnelBore Room(StationHall h)
        {
            float width = h.Right - h.Left, height = h.Roof - h.Floor;
            return new TunnelBore
            {
                // As a road's: tiled walls, and lamps along the ceiling.
                Path = LineTunnelBores.Beside(h.Path, (h.Left + h.Right) * 0.5f), Use = TunnelUse.Road, Room = true, Lit = h.Lit, LampSpacing = 6f, Lining = Wall,
                Outline = h.Rise > 0f ? BoreOutline.Arched(width, height, h.Floor, Math.Min(h.Rise, height)) : BoreOutline.Box(width, height, h.Floor), FloorLevel = h.Floor,
                WalkwayLeft = h.PlatformLeft > 0f, WalkwayRight = h.PlatformRight > 0f, WalkwayWidth = Math.Max(h.PlatformLeft, h.PlatformRight), WalkwayHeight = h.PlatformHeight,
            };
        }

        // ---------------------------------------------------------------- halls that overlap

        /// <summary>The halls with those that overlap at one level joined: two platforms facing each other each bring a box.</summary>
        public static List<StationHall> Merged(IReadOnlyList<StationHall> halls)
        {
            var left = new List<StationHall>();
            foreach (StationHall h in halls)
            {
                if (h?.Path == null || h.Path.Length < 2 || h.Right - h.Left < 1f) continue;
                left.Add(new StationHall
                {
                    Path = h.Path, Left = h.Left, Right = h.Right, Floor = h.Floor, Roof = h.Roof, Rise = h.Rise,
                    PlatformLeft = h.PlatformLeft, PlatformRight = h.PlatformRight, PlatformHeight = h.PlatformHeight, Lit = h.Lit,
                });
            }

            // The longest first: the others are measured along it. By place among equals, so the order they come in does not matter.
            left.Sort((a, b) =>
            {
                int c = LengthOf(b).CompareTo(LengthOf(a));
                if (c != 0) return c;
                c = a.Path[0].X.CompareTo(b.Path[0].X);
                return c != 0 ? c : a.Path[0].Z.CompareTo(b.Path[0].Z);
            });
            for (int i = 0; i < left.Count; i++)
            {
                bool joined = true;
                while (joined)
                {
                    joined = false;
                    for (int k = left.Count - 1; k > i; k--)
                    {
                        if (!Join(left[i], left[k])) continue;
                        left.RemoveAt(k);
                        joined = true;
                    }
                }
            }

            return left;
        }

        static float LengthOf(StationHall h) => new TunnelBore { Path = h.Path }.Length;

        static bool Join(StationHall into, StationHall other)
        {
            var line = new TunnelBore { Path = into.Path };
            var second = new TunnelBore { Path = other.Path };
            float from = float.MaxValue, to = float.MinValue, left = float.MaxValue, right = float.MinValue, floor = float.MaxValue, roof = float.MinValue;
            float length = second.Length;
            bool together = false;
            int steps = Math.Max(1, (int)Math.Ceiling(length / Step));
            for (int i = 0; i <= steps; i++)
            {
                Vector3 at = second.At(length * i / steps, out Vector2 way);
                float low = float.MaxValue, high = float.MinValue, along = 0f;
                for (int k = 0; k < 2; k++)
                {
                    float side = k == 0 ? other.Left : other.Right;
                    if (!TunnelBoreRegistry.Project(line, at + new Vector3(way.Y, 0f, -way.X) * side, out BoreSpot s, out float past)) return false;
                    if (Math.Abs(s.Up) > Level || Math.Abs(Vector2.Dot(s.Forward, way)) < 0.8f) return false;
                    // The line goes on straight beyond its ends.
                    along = s.Along < line.Length * 0.5f ? s.Along - past : s.Along + past;
                    from = Math.Min(from, along);
                    to = Math.Max(to, along);
                    low = Math.Min(low, s.Across);
                    high = Math.Max(high, s.Across);
                    floor = Math.Min(floor, other.Floor + s.Up);
                    roof = Math.Max(roof, other.Roof + s.Up);
                }

                together |= along > -0.1f && along < line.Length + 0.1f && low < into.Right - 0.1f && high > into.Left + 0.1f;
                left = Math.Min(left, low);
                right = Math.Max(right, high);
            }

            if (!together) return false;
            // A platform drawn along a wall that moves out would move with it: the other hall's own stands there.
            if (left < into.Left - 0.1f) into.PlatformLeft = 0f;
            if (right > into.Right + 0.1f) into.PlatformRight = 0f;
            into.Left = Math.Min(into.Left, left);
            into.Right = Math.Max(into.Right, right);
            into.Floor = Math.Min(into.Floor, floor);
            into.Roof = Math.Max(into.Roof, roof);
            into.Rise = Math.Max(into.Rise, other.Rise);
            into.Lit |= other.Lit;
            into.Path = Longer(into.Path, Math.Max(0f, -from), Math.Max(0f, to - line.Length));
            return true;
        }

        /// <summary>A line carried on straight at either end.</summary>
        public static Vector3[] Longer(Vector3[] path, float before, float after)
        {
            var longer = new List<Vector3>(path);
            if (after > 0.05f) longer.Add(On(path[path.Length - 2], path[path.Length - 1], after));
            if (before > 0.05f) longer.Insert(0, On(path[1], path[0], before));
            return longer.ToArray();
        }

        static Vector3 On(Vector3 a, Vector3 b, float by)
        {
            float x = b.X - a.X, z = b.Z - a.Z, l = (float)Math.Sqrt(x * x + z * z);
            return l < 1e-3f ? b : b + (b - a) * (by / l);
        }

        // ---------------------------------------------------------------- the bores through a hall

        /// <summary>The bores that run through a hall, and where along each; the hall is widened to hold them whole.</summary>
        static List<(TunnelBore bore, float from, float to)> TakeIn(StationHall hall, IReadOnlyCollection<TunnelBore> bores)
        {
            var line = new TunnelBore { Path = hall.Path };
            Bounds(hall.Path, out Vector2 low, out Vector2 high);
            var through = new List<(TunnelBore bore, float from, float to)>();
            // Again while it grows: made wider for one bore, it may reach the next.
            for (int round = 0; round < 4; round++)
            {
                float left = hall.Left, right = hall.Right;
                through.Clear();
                foreach (TunnelBore b in bores)
                {
                    if (b.Room) continue;
                    float reach = Math.Max(-hall.Left, hall.Right) + b.Outline.HalfWidth + 1f;
                    Bounds(b.Path, out Vector2 l, out Vector2 h);
                    if (h.X < low.X - reach || l.X > high.X + reach || h.Y < low.Y - reach || l.Y > high.Y + reach) continue;
                    if (Stretch(hall, line, b, out float from, out float to)) through.Add((b, from, to));
                }

                if (hall.Left >= left - 0.01f && hall.Right <= right + 0.01f) break;
            }

            return through;
        }

        static void Bounds(Vector3[] path, out Vector2 low, out Vector2 high)
        {
            low = new Vector2(float.MaxValue);
            high = new Vector2(float.MinValue);
            foreach (Vector3 p in path)
            {
                var flat = new Vector2(p.X, p.Z);
                low = Vector2.Min(low, flat);
                high = Vector2.Max(high, flat);
            }
        }

        static bool Stretch(StationHall hall, TunnelBore line, TunnelBore b, out float from, out float to)
        {
            from = float.MaxValue;
            to = float.MinValue;
            float hw = b.Outline.HalfWidth, length = b.Length, left = hall.Left, right = hall.Right, floor = hall.Floor, roof = hall.Roof;
            int steps = Math.Max(1, (int)Math.Ceiling(length / Step));
            for (int i = 0; i <= steps; i++)
            {
                float d = length * i / steps;
                if (!Within(hall, line, b, d, out BoreSpot s)) continue;
                from = Math.Min(from, d);
                to = Math.Max(to, d);
                left = Math.Min(left, s.Across - hw - Margin);
                right = Math.Max(right, s.Across + hw + Margin);
                floor = Math.Min(floor, s.Up + Math.Max(b.FloorLevel, b.Outline.Floor));
                roof = Math.Max(roof, s.Up + b.Outline.Roof + Margin);
            }

            if (from > to) return false;
            float step = length / steps;
            from = Edge(hall, line, b, from, Math.Max(0f, from - step));
            to = Edge(hall, line, b, to, Math.Min(length, to + step));
            if (to - from < 1f) return false;
            // A platform along a wall that moves out for a bore would stand in the bore: none is drawn there then.
            if (left < hall.Left - 0.01f) hall.PlatformLeft = 0f;
            if (right > hall.Right + 0.01f) hall.PlatformRight = 0f;
            hall.Left = left;
            hall.Right = right;
            hall.Floor = floor;
            hall.Roof = roof;
            return true;
        }

        static bool Within(StationHall hall, TunnelBore line, TunnelBore b, float d, out BoreSpot s)
        {
            Vector3 p = b.At(d, out Vector2 way);
            return TunnelBoreRegistry.Project(line, p, out s, out float past) && past <= 0.001f && Math.Abs(s.Up) <= Level && Math.Abs(Vector2.Dot(s.Forward, way)) > 0.7f
                && s.Across + b.Outline.HalfWidth > hall.Left + LeastOverlap && s.Across - b.Outline.HalfWidth < hall.Right - LeastOverlap;
        }

        /// <summary>Where a bore goes through the end wall, between a place inside and one outside.</summary>
        static float Edge(StationHall hall, TunnelBore line, TunnelBore b, float inside, float outside)
        {
            if (Within(hall, line, b, outside, out _)) return outside;
            for (int i = 0; i < 8; i++)
            {
                float mid = (inside + outside) * 0.5f;
                if (Within(hall, line, b, mid, out _)) inside = mid;
                else outside = mid;
            }

            return inside;
        }
    }
}
