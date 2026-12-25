using System;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// How a camera goes through tunnels (#1679), without a game engine: whether it is in one, where it may stand
    /// there, and how it goes in and comes out. Over the bores of <see cref="TunnelBoreRegistry"/>. The ground is a
    /// function of x and z. Main thread only.
    /// </summary>
    public static class TunnelCamera
    {
        /// <summary>How far the camera keeps from the walls, metres.</summary>
        public const float Clearance = 0.4f;

        /// <summary>A camera chasing something from further than this stays above the ground when it goes into a tunnel.</summary>
        public const float ChaseFrom = 60f;

        /// <summary>The free camera goes in, and stays in, only this close to what it looks at; zoomed out further it rises out of the ground.</summary>
        public const float FreeFrom = 40f;

        /// <summary>What the free camera looks at in a tunnel: this far above the road or rails, metres.</summary>
        public const float FocusHeight = 1.6f;

        /// <summary>The camera's height above the ground outside while it looks into a tunnel, at least.</summary>
        const float OutsideClearance = 0.5f;

        /// <summary>
        /// Whether a point is in a bore, <paramref name="clearance"/> from its walls. The bore it was in last is asked first.
        /// Past an end that goes on underground a little is still in it, so no gap opens at a bend between two bores.
        /// </summary>
        public static bool Holds(Vector3 p, float clearance, ref TunnelBore bore, out BoreSpot spot)
        {
            if (bore != null && In(bore, p, clearance, out spot)) return true;
            foreach (TunnelBore b in TunnelBoreRegistry.All)
            {
                if (ReferenceEquals(b, bore) || !Near(b, p) || !In(b, p, clearance, out spot)) continue;
                bore = b;
                return true;
            }

            spot = default;
            return false;
        }

        static bool Near(TunnelBore b, Vector3 p)
        {
            // Half the bore's length and size round the middle of its ends: a cheap first look.
            Vector3 a = b.Path[0], z = b.Path[b.Path.Length - 1];
            float reach = b.Length * 0.5f + b.Outline.HalfWidth + 2f, x = (a.X + z.X) * 0.5f - p.X, y = (a.Z + z.Z) * 0.5f - p.Z;
            return x * x + y * y <= reach * reach;
        }

        static bool In(TunnelBore b, Vector3 p, float clearance, out BoreSpot spot)
        {
            if (!TunnelBoreRegistry.Project(b, p, out spot, out float past)) return false;
            if (past > 0f && ((spot.Along > b.Length * 0.5f ? b.End.Open : b.Start.Open) || past > 1f)) return false;
            if (b.HasDeckAt(spot.Along) && spot.Up > b.DeckUnder - clearance && spot.Up < b.DeckTop + clearance * 0.5f) return false;
            return b.Outline.Grown(-clearance).Contains(spot.Across, spot.Up) && spot.Up > Math.Max(b.FloorLevel, b.Outline.Floor) + clearance * 0.5f;
        }

        /// <summary>
        /// How far a camera may go from what it looks at towards where it wants to be, 0 to 1, without leaving the bore
        /// but by an open mouth, and without going under the ground outside. <paramref name="inside"/>: it ends in a bore.
        /// </summary>
        public static float Reach(Vector3 focus, Vector3 wanted, Func<float, float, float> ground, out bool inside)
        {
            float length = Vector3.Distance(focus, wanted);
            int steps = Math.Max(1, (int)Math.Ceiling(length / 0.35f));
            TunnelBore bore = null;
            bool Free(Vector3 p) => p.Y >= ground(p.X, p.Z) + OutsideClearance;
            inside = Holds(focus, 0.05f, ref bore, out BoreSpot last);
            float reached = 0f;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Vector3.Lerp(focus, wanted, i / (float)steps);
                bool now = Holds(p, Clearance, ref bore, out BoreSpot spot);
                if (now)
                {
                    // From outside only through a mouth, not through the roof where the ground is thin.
                    if (!inside && !AtMouth(spot)) break;
                    last = spot;
                }
                else if (!Free(p) || (inside && !AtMouth(last)))
                {
                    break;
                }

                inside = now;
                reached = i / (float)steps;
            }

            return reached;
        }

        static bool AtMouth(in BoreSpot s) => (s.Bore.Start.Open && s.Along < 2f) || (s.Bore.End.Open && s.Along > s.Bore.Length - 2f);

        /// <summary>A place kept <paramref name="clearance"/> inside the outline of a bore it is in (a driver's eyes on a bend): unchanged when it is in none.</summary>
        public static Vector3 Keep(Vector3 p, float clearance)
        {
            if (!TunnelBoreRegistry.TryLocate(p, 1f, out BoreSpot s)) return p;
            return Kept(s, clearance);
        }

        static Vector3 Kept(in BoreSpot s, float clearance)
        {
            BoreOutline o = s.Bore.Outline;
            float half = Math.Max(0f, o.HalfWidth - clearance), x = Math.Max(-half, Math.Min(half, s.Across));
            float low = Math.Max(o.BottomAt(x), s.Bore.FloorLevel) + clearance, high = Math.Max(low, o.TopAt(x) - clearance);
            if (s.Bore.HasDeckAt(s.Along))
            {
                // On the deck it is on.
                if (s.Up > (s.Bore.DeckUnder + s.Bore.DeckTop) * 0.5f) low = Math.Max(low, s.Bore.DeckTop + clearance);
                else high = Math.Min(high, s.Bore.DeckUnder - clearance);
                high = Math.Max(low, high);
            }

            float y = Math.Max(low, Math.Min(high, s.Up));
            // A round bore is narrow at its floor: in from the wall at that height too.
            half = Math.Max(0f, o.HalfWidthAt(y) - clearance);
            x = Math.Max(-half, Math.Min(half, x));
            return s.Surface + new Vector3(s.Forward.Y * x, y, -s.Forward.X * x);
        }

        /// <summary>
        /// Whether the free camera goes in when what it looks at moves from one place on the ground to another: through
        /// an open mouth, inwards, on the level of the road there, and with the camera itself lower than the mouth's
        /// roof and near. So it never drops in from the hill above, nor from high up.
        /// </summary>
        public static bool Enters(Vector3 from, Vector3 to, Vector3 camera, float distance, out TunnelBore bore)
        {
            bore = null;
            if (distance > FreeFrom || !TunnelBoreRegistry.NearMouth(to.X, to.Z)) return false;
            foreach (TunnelBore b in TunnelBoreRegistry.All)
            {
                for (int i = 0; i < 2; i++)
                {
                    bool atEnd = i == 1;
                    if (!(atEnd ? b.End.Open : b.Start.Open)) continue;
                    Vector3 mouth = b.At(atEnd ? b.Length : 0f, out Vector2 inward);
                    if (atEnd) inward = -inward;
                    float before = (from.X - mouth.X) * inward.X + (from.Z - mouth.Z) * inward.Y;
                    float after = (to.X - mouth.X) * inward.X + (to.Z - mouth.Z) * inward.Y;
                    if (before > 0f || after <= 0f || after - before > 200f) continue;
                    float t = before / (before - after), x = from.X + (to.X - from.X) * t - mouth.X, z = from.Z + (to.Z - from.Z) * t - mouth.Z;
                    if (Math.Abs(x * inward.Y - z * inward.X) > b.Outline.HalfWidth) continue;
                    // The hill over the mouth is as much "before" it as the road is: the level tells them apart.
                    if (Math.Abs(from.Y - mouth.Y) > 3f || camera.Y > mouth.Y + b.Outline.Roof || camera.Y < mouth.Y + b.Outline.Floor - 3f) continue;
                    bore = b;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Moves what the free camera looks at through the tunnels: along the bore it is in, never through a wall, on into the
        /// next bore, and out at an open mouth, where <paramref name="bore"/> becomes null and the place is the one asked for.
        /// </summary>
        public static Vector3 Move(ref TunnelBore bore, Vector3 to)
        {
            for (int i = 0; i < 4 && bore != null; i++)
            {
                TunnelBoreRegistry.Project(bore, to, out BoreSpot s, out float past);
                if (past <= 0f) return Focus(s);
                bool atEnd = s.Along > bore.Length * 0.5f;
                if (atEnd ? bore.End.Open : bore.Start.Open)
                {
                    bore = null;
                    return to;
                }

                if (!TunnelBoreRegistry.TryNext(bore, atEnd, out TunnelBore next, out _)) return Focus(s);
                TunnelBoreRegistry.Project(next, to, out BoreSpot on, out float beyond);
                if (beyond > 0f && beyond >= past) return Focus(s);   // the bend's outer corner: not further on in the next either
                bore = next;
                if (beyond <= 0f) return Focus(on);
            }

            return to;
        }

        /// <summary>The place in the bore the camera looks at: over the road or rails, a metre from the walls.</summary>
        static Vector3 Focus(BoreSpot s)
        {
            s.Up = FocusHeight;
            return Kept(s, Math.Min(1f, s.Bore.Outline.HalfWidth * 0.5f));
        }
    }
}
