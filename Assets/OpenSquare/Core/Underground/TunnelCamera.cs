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

        /// <summary>The free camera goes in when it is no higher than this over what it looks at, a share of its distance (about 37 degrees down; its own angle at 40 m is 25).</summary>
        const float SteepestIn = 0.6f;

        /// <summary>What the free camera looks at in a tunnel: this far above the road or rails, metres.</summary>
        public const float FocusHeight = 1.6f;

        /// <summary>How far beside a mouth the way in may still meet its plane, metres: half the wall between the two bores of a road with a bore for each direction.</summary>
        const float BesideMouth = 2.5f;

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
            if (b.TryRamp(spot.Along, out DeckRamp r))
            {
                // Not in the wall between the two roads, nor in the hollow under the upper one.
                float beside = (spot.Across - r.Edge) * r.Side, up = r.UpAt(spot.Along);
                if (beside > 0f ? spot.Up < up + clearance * 0.5f : beside > -r.Wall - clearance * 0.5f && spot.Up < up + clearance) return false;
            }

            if (b.Columns != null)
            {
                float near = b.ColumnHalf + clearance * 0.5f;
                foreach (Vector2 c in b.Columns)
                {
                    if (Math.Abs(p.X - c.X) < near && Math.Abs(p.Z - c.Y) < near) return false;
                }
            }

            return b.OutlineAt(spot.Along).Grown(-clearance).Contains(spot.Across, spot.Up) && spot.Up > Floor(b, spot.Along) + clearance * 0.5f;
        }

        /// <summary>A floor deeper than this under the running surface is one a monorail's beam stands over or its cars hang above, metres; a shallower one is filled by the track, a railway's or a funicular's bed.</summary>
        const float OpenBelow = 1.2f;

        /// <summary>The lowest a camera may be: the road, the rails or a canal's water, or the floor well below a monorail's beam, over the running surface.</summary>
        static float Floor(TunnelBore b, float along)
        {
            float floor = b.FloorAt(along);
            return b.Use == TunnelUse.Canal || floor > -OpenBelow ? Math.Max(0f, floor) : floor;
        }

        /// <summary>
        /// How steeply the bore at <paramref name="focus"/> rises towards a camera standing back from it, degrees, negative
        /// where it falls that way: the camera's pitch there, so it stands over the road on a grade too and not in the floor
        /// or the roof. 0 outside a bore and in a junction's cavern.
        /// </summary>
        /// <param name="back">Which way the camera stands from what it looks at, on the map.</param>
        public static float Rise(Vector3 focus, Vector2 back)
        {
            if (!TunnelBoreRegistry.TryLocate(focus, 0.2f, out BoreSpot s) || s.Bore.Room || back.LengthSquared() < 1e-6f) return 0f;
            float from = Math.Max(0f, s.Along - RiseOver), to = Math.Min(s.Bore.Length, s.Along + RiseOver);
            if (to - from < 0.5f) return 0f;
            float grade = (s.Bore.At(to, out _).Y - s.Bore.At(from, out _).Y) / (to - from);
            // Looking across the bore there is no grade.
            return (float)(Math.Atan(grade * Vector2.Dot(Vector2.Normalize(back), s.Forward)) * 180.0 / Math.PI);
        }

        /// <summary>The grade of a bore is taken over this far to both sides, metres.</summary>
        const float RiseOver = 6f;

        /// <summary>
        /// How far a camera may go from what it looks at towards where it wants to be, 0 to 1, without leaving the bore
        /// but by an open mouth, and without going under the ground outside. <paramref name="inside"/>: it ends in a bore.
        /// </summary>
        public static float Reach(Vector3 focus, Vector3 wanted, Func<float, float, float> ground, out bool inside)
        {
            float length = Vector3.Distance(focus, wanted);
            int steps = Math.Max(1, (int)Math.Ceiling(length / 0.35f));
            TunnelBore bore = null;
            inside = Holds(focus, 0.05f, ref bore, out BoreSpot last);
            // What is looked at outside may lie on the ground itself (the free camera's, just out of a mouth): the
            // way back from it starts as low as it is, or the camera would stay in it.
            float low = inside ? 0f : Math.Clamp(ground(focus.X, focus.Z) + OutsideClearance - focus.Y, 0f, OutsideClearance);
            bool Free(Vector3 p) => p.Y >= ground(p.X, p.Z) + OutsideClearance - low;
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

        /// <summary>
        /// How long a camera that was in a tunnel goes on as in it once neither what it looks at nor its own place is in
        /// a bore, seconds: mostly it gets out by itself in that time, else the ordinary view from above takes over.
        /// </summary>
        public const float GivesUpAfter = 4f;

        /// <summary>
        /// Whether a camera that has been in a tunnel is in it still. While what it looks at is in a bore, it is. Once
        /// that has come out of a mouth, it is for as long as the camera's own place is in the bore still
        /// (<see cref="Reach"/> ends in one): stopped just outside a mouth, with the hill over the tunnel where the
        /// camera would stand at its distance, it looks out of the mouth and does not jump onto the hill, however long
        /// it stays there (a short cutting between two tunnels, #1757). With both outside it goes on for
        /// <see cref="GivesUpAfter"/> seconds more. Never when it was not in the tunnel's view, nor from too far away.
        /// </summary>
        /// <param name="focusInside">What it looks at is in a bore.</param>
        /// <param name="cameraInside">Its own place, as near as it could come to where it wants to be, is in a bore.</param>
        /// <param name="within">It was in the tunnel's view until now.</param>
        /// <param name="near">It is close enough to what it looks at to fit in a bore.</param>
        /// <param name="secondsOut">Seconds since what it looks at, or its own place, was last in a bore.</param>
        public static bool Stays(bool focusInside, bool cameraInside, bool within, bool near, float secondsOut) =>
            focusInside || (within && near && (cameraInside || secondsOut <= GivesUpAfter));

        static bool AtMouth(in BoreSpot s) => (s.Bore.Start.Open && s.Along < 2f) || (s.Bore.End.Open && s.Along > s.Bore.Length - 2f);

        /// <summary>A place kept <paramref name="clearance"/> inside the outline of a bore it is in (a driver's eyes on a bend): unchanged when it is in none.</summary>
        public static Vector3 Keep(Vector3 p, float clearance)
        {
            if (!TunnelBoreRegistry.TryLocate(p, 1f, out BoreSpot s)) return p;
            return Kept(s, clearance);
        }

        /// <summary>Which of two roads, one over or beside the other, a place belongs to: 1 the upper, 0 the lower, -1 where there is only one floor.</summary>
        static int Deck(in BoreSpot s)
        {
            if (s.Bore.TryRamp(s.Along, out DeckRamp r)) return (s.Across - r.Edge) * r.Side > 0f ? 1 : 0;
            return !s.Bore.HasDeckAt(s.Along) ? -1 : s.Up > (s.Bore.DeckUnder + s.Bore.DeckTop) * 0.5f ? 1 : 0;
        }

        /// <param name="deck">The road it is to stay on, as <see cref="Deck"/> has it; -1 for the one it is on.</param>
        static Vector3 Kept(in BoreSpot s, float clearance, int deck = -1)
        {
            TunnelBore b = s.Bore;
            BoreOutline o = b.OutlineAt(s.Along);
            float half = Math.Max(0f, o.HalfWidth - clearance), left = -half, right = half;
            if (deck < 0) deck = Deck(s);
            float least = float.NegativeInfinity, most = float.PositiveInfinity;
            if (b.TryRamp(s.Along, out DeckRamp r))
            {
                float edge = deck == 1 ? r.Edge + r.Side * clearance : r.Edge - r.Side * (r.Wall + clearance);
                if (deck == 1) least = r.UpAt(s.Along) + clearance;
                if (deck == 1 == r.Side > 0) left = Math.Max(left, edge);
                else right = Math.Min(right, edge);
            }
            else if (b.HasDeckAt(s.Along))
            {
                if (deck == 1) least = b.DeckTop + clearance;
                else most = b.DeckUnder - clearance;
            }

            float Within(float v, float from, float to) => from > to ? (from + to) * 0.5f : Math.Max(from, Math.Min(to, v));
            float x = Within(s.Across, left, right);
            float low = Math.Max(least, Math.Max(o.BottomAt(x), Floor(b, s.Along)) + clearance), high = Math.Max(low, Math.Min(most, o.TopAt(x) - clearance));
            float y = Math.Max(low, Math.Min(high, s.Up));
            // A round bore is narrow at its floor: in from the wall at that height too.
            half = Math.Max(0f, o.HalfWidthAt(y) - clearance);
            x = Within(x, Math.Max(left, -half), Math.Min(right, half));
            return s.Surface + new Vector3(s.Forward.Y * x, y, -s.Forward.X * x);
        }

        /// <summary>
        /// Whether the free camera goes in when what it looks at moves from one place on the ground to another: through
        /// an open mouth, inwards, on the level of the road there, with the camera near and not looking steeply down.
        /// So it never drops in from the hill above, nor from high up.
        /// </summary>
        /// <param name="start">The place just within the mouth where it went in, to go on from with <see cref="Move(ref TunnelBore, Vector3, Vector3)"/>.</param>
        public static bool Enters(Vector3 from, Vector3 to, Vector3 camera, float distance, out TunnelBore bore, out Vector3 start)
        {
            bore = null;
            start = from;
            if (distance > FreeFrom || !TunnelBoreRegistry.NearMouth(to.X, to.Z)) return false;
            float least = float.MaxValue;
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
                    // Along the middle of a road with a bore for each direction it meets the wall between them: the nearer bore takes it.
                    float across = x * inward.Y - z * inward.X, beside = Math.Abs(across) - b.Outline.HalfWidth;
                    if (beside > BesideMouth || beside >= least) continue;
                    // The hill over the mouth is as much "before" it as the road is: the level tells them apart.
                    if (Math.Abs(from.Y - mouth.Y) > 3f || camera.Y > mouth.Y + Math.Max(b.Outline.Roof, FocusHeight + distance * SteepestIn) || camera.Y < mouth.Y + b.Outline.Floor - 3f) continue;
                    bore = b;
                    least = Math.Max(0f, beside);
                    if (beside > 0f) across = Math.Sign(across) * Math.Max(0f, b.Outline.HalfWidth - 1f);
                    // However far before the mouth the move began (a slow frame, a fast one): from there it would be out again at once.
                    start = new Vector3(mouth.X + inward.Y * across + inward.X * 0.05f, mouth.Y, mouth.Z - inward.X * across + inward.Y * 0.05f);
                    if (least <= 0f) return true;
                }
            }

            return bore != null;
        }

        public static bool Enters(Vector3 from, Vector3 to, Vector3 camera, float distance, out TunnelBore bore) => Enters(from, to, camera, distance, out bore, out _);

        /// <summary>
        /// Moves what the free camera looks at through the tunnels: along the bore it is in, never through a wall, on into the
        /// next bore, freely about a junction's cavern and into any arm of it, and out at an open mouth, where
        /// <paramref name="bore"/> becomes null and the place is the one asked for. It stays on the deck it is on.
        /// </summary>
        public static Vector3 Move(ref TunnelBore bore, Vector3 from, Vector3 to)
        {
            // In short steps, so it goes round a bend or a ring instead of being held at its wall.
            float dx = to.X - from.X, dz = to.Z - from.Z;
            int steps = Math.Max(1, Math.Min(300, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / 1.5)));
            Vector3 step = (to - from) / steps;
            for (int i = 0; i < steps; i++)
            {
                from = Step(ref bore, from, from + step);
                if (bore == null) return to;
            }

            return from;
        }

        /// <summary>
        /// How far the free camera's heading turns, in degrees clockwise seen from above, when what it looks at has gone
        /// along a tunnel from one place to another: as far as the tunnel bends between them. So a view along the tunnel
        /// stays along it round a bend, and "forward" goes on along the road instead of into the wall. Nothing in a
        /// junction's cavern, where it moves freely, nor once it is out.
        /// </summary>
        public static float Turn(TunnelBore before, Vector3 from, TunnelBore after, Vector3 to)
        {
            if (before == null || after == null || before.Room || after.Room) return 0f;
            if (!TunnelBoreRegistry.Project(before, from, out BoreSpot a, out _) || !TunnelBoreRegistry.Project(after, to, out BoreSpot b, out _)) return 0f;
            Vector2 f = a.Forward, g = b.Forward;
            float dot = f.X * g.X + f.Y * g.Y;
            // The next bore may be drawn the other way round: it is the same road still.
            if (dot < 0f)
            {
                g = -g;
                dot = -dot;
            }

            return (float)(Math.Atan2(g.X * f.Y - g.Y * f.X, dot) * 180.0 / Math.PI);
        }

        /// <summary>The same in one step, on the lower deck where there are two.</summary>
        public static Vector3 Move(ref TunnelBore bore, Vector3 to) => Step(ref bore, null, to);

        static Vector3 Step(ref TunnelBore bore, Vector3? from, Vector3 to)
        {
            int deck = 0;
            for (int i = 0; i < 6 && bore != null; i++)
            {
                if (i == 0 && from.HasValue && TunnelBoreRegistry.Project(bore, from.Value, out BoreSpot was, out _)) deck = Deck(was);
                TunnelBoreRegistry.Project(bore, to, out BoreSpot s, out float past);
                if (bore.Room)
                {
                    float free = bore.OutlineAt(s.Along).HalfWidth - 1f;
                    if ((past > 0f || Math.Abs(s.Across) > free) && Door(bore, from, to, out BoreSpot through))
                    {
                        bore = through.Bore;
                        return Focus(through, deck);
                    }

                    return Focus(s, deck);
                }

                if (TunnelBoreRegistry.RoomAt(bore, s.Along) is TunnelBore room)
                {
                    TunnelBoreRegistry.Project(room, to, out BoreSpot there, out float outside);
                    // Well in, or in the opening and on its way along the cavern: the arm's own side walls are not there to hold it.
                    bool free = outside <= 0f && Math.Abs(there.Across) <= room.OutlineAt(there.Along).HalfWidth - 1f;
                    if (Deep(bore, s.Along) || (free && from.HasValue && !Leaves(s, from.Value, to)))
                    {
                        bore = room;
                        return Focus(there, deck);
                    }
                }

                if (past <= 0f) return Focus(s, deck);
                bool atEnd = s.Along > bore.Length * 0.5f;
                if (atEnd ? bore.End.Open : bore.Start.Open)
                {
                    bore = null;
                    return to;
                }

                if (!TunnelBoreRegistry.TryNext(bore, atEnd, out TunnelBore next, out _)) return Focus(s, deck);
                TunnelBoreRegistry.Project(next, to, out BoreSpot on, out float beyond);
                if (beyond > 0f && beyond >= past) return Focus(s, deck);   // the bend's outer corner: not further on in the next either
                bore = next;
                if (beyond <= 0f) return Focus(on, deck);
            }

            return to;
        }

        /// <summary>How far to both sides of where a bore meets a cavern's wall what is looked at is in the bore, metres.</summary>
        const float DoorZone = 3f;

        /// <summary>Whether a place along a bore lies well within a cavern it runs in.</summary>
        static bool Deep(TunnelBore bore, float along)
        {
            foreach ((float from, float to) in bore.Gaps ?? Array.Empty<(float, float)>())
            {
                if (along < from || along > to) continue;
                float zone = Math.Min(DoorZone, (to - from) * 0.4f);
                return !(from > 0.1f && along - from < zone) && !(to < bore.Length - 0.1f && to - along < zone);
            }

            return false;
        }

        /// <summary>Whether a step goes out of the cavern along this arm, rather than past its opening.</summary>
        static bool Leaves(in BoreSpot s, Vector3 from, Vector3 to)
        {
            float x = to.X - from.X, z = to.Z - from.Z, along = x * s.Forward.X + z * s.Forward.Y, length = (float)Math.Sqrt(x * x + z * z);
            foreach ((float start, float stop) in s.Bore.Gaps)
            {
                if (start > 0.1f && Math.Abs(s.Along - start) <= DoorZone && -along >= 0.5f * length) return true;
                if (stop < s.Bore.Length - 0.1f && Math.Abs(s.Along - stop) <= DoorZone && along >= 0.5f * length) return true;
            }

            return false;
        }

        /// <summary>The arm of a cavern whose opening a step leads into.</summary>
        static bool Door(TunnelBore room, Vector3? by, Vector3 p, out BoreSpot spot)
        {
            spot = default;
            float best = float.PositiveInfinity;
            foreach ((TunnelBore b, float from, float to) in TunnelBoreRegistry.Through(room))
            {
                if (!TunnelBoreRegistry.Project(b, p, out BoreSpot s, out float past) || past > 0f || Math.Abs(s.Across) > b.Outline.HalfWidth) continue;
                bool near = (from > 0.1f && Math.Abs(s.Along - from) <= DoorZone) || (to < b.Length - 0.1f && Math.Abs(s.Along - to) <= DoorZone);
                if (!near || Deep(b, s.Along) || (by.HasValue && !Leaves(s, by.Value, p)) || Math.Abs(s.Across) >= best) continue;
                best = Math.Abs(s.Across);
                spot = s;
            }

            return spot.Bore != null;
        }

        /// <summary>What the free camera looks at when it lets go of something in a bore: over the road or rails there, on the same deck.</summary>
        public static Vector3 Settle(TunnelBore bore, Vector3 p)
        {
            if (bore == null || !TunnelBoreRegistry.Project(bore, p, out BoreSpot s, out _)) return p;
            return Focus(s, Deck(s));
        }

        /// <summary>The place in the bore the camera looks at: over the road or rails, a metre from the walls.</summary>
        static Vector3 Focus(BoreSpot s, int deck)
        {
            // Where the floor lies well below the rail, what runs there hangs from it.
            s.Up = Math.Min(0f, Floor(s.Bore, s.Along)) + FocusHeight;
            if (s.Bore.TryRamp(s.Along, out DeckRamp r))
            {
                if (deck < 0) deck = Deck(s);
                if (deck == 1) s.Up = r.UpAt(s.Along) + FocusHeight;
            }
            else if (deck == 1 && s.Bore.HasDeckAt(s.Along)) s.Up = s.Bore.DeckTop + FocusHeight;
            else if (deck < 0) deck = Deck(s);

            return Kept(s, Math.Min(1f, s.Bore.OutlineAt(s.Along).HalfWidth * 0.5f), deck);
        }
    }
}
