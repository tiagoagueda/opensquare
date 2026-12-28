using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>One thing below ground that a room of a landmark or building cannot be dug through (#1688), and where on the map they meet.</summary>
    public sealed class InTheWay
    {
        public UndergroundOwner Owner;

        /// <summary>Which of the rooms asked for it is in the way of (its index).</summary>
        public int Room;

        /// <summary>The pieces of it inside that room's envelope, in the index's order: what to show in the underground view.</summary>
        public readonly List<UndergroundVolume> Volumes = new List<UndergroundVolume>();

        /// <summary>Where they meet (absolute elevation): on its axis, or at the room's edge when only its side reaches in.</summary>
        public Vector3 At;

        /// <summary>Half the width of what runs into the other there, metres: how wide a mark on the map is.</summary>
        public float HalfWidth;
    }

    /// <summary>The outcome of <see cref="SitingCheck.Judge"/>.</summary>
    public sealed class SitingVerdict
    {
        /// <summary>What cannot be moved: one entry for each thing and each room it is in the way of, in the index's order.</summary>
        public readonly List<InTheWay> Blocking = new List<InTheWay>();

        public bool Blocked => Blocking.Count > 0;

        /// <summary>How many volumes of utility lines are moved, the metres of line (transitions included) and the price in cents.</summary>
        public int Relocated;
        public float RelocateLength;
        public long RelocateCents;
    }

    /// <summary>
    /// Whether what a landmark or a building put down by hand keeps below ground (<see cref="AssetUnderground"/>) may be
    /// dug where it is placed (issue #1688): the opposite direction of #1684, which keeps later works out of it. A
    /// tunnel, a station, a car park, a mall or a gallery refuses it, whoever builds it; pipes and cables are moved at
    /// the price a car park moves them for (<see cref="ClashCheck.RelocatePerMetreCents"/>); basements and foundations
    /// are kept apart above ground. Plain arithmetic in a fixed order, so every machine gets the same answer.
    /// </summary>
    public static class SitingCheck
    {
        /// <summary>
        /// What such a room does about something in its way. Not <see cref="ClashCheck.Action"/> of a foundation: a grown
        /// building's developer moves the service lines under its plot, which the city pays for here.
        /// </summary>
        public static ClashAction Action(UndergroundKind inWay) => inWay switch
        {
            UndergroundKind.Foundation => ClashAction.Ignore,
            UndergroundKind.UtilityLine => ClashAction.Relocate,
            _ => ClashAction.Block,
        };

        /// <summary>The kinds that matter, as a <see cref="ClashCheck.Mask"/>: all but foundations.</summary>
        public static readonly uint Relevant = ClashCheck.AllKinds & ~ClashCheck.Mask(UndergroundKind.Foundation);

        /// <summary>
        /// Metres round a room that was there before which still count as its place in an upgrade: the newer model of the
        /// same landmark is measured a little differently. An estimate.
        /// </summary>
        public const float SamePlace = 1f;

        /// <summary>
        /// Checks the rooms of what is being placed, all together, against what is below ground.
        /// </summary>
        /// <param name="rooms">The boxes it keeps below ground, of whatever owner.</param>
        /// <param name="existing">What is there; its own decks' tunnels and lines left out.</param>
        /// <param name="held">The rooms it takes the place of (the landmark it is built over, the place it is moved from), or null: the lines through them were moved already.</param>
        /// <param name="heldPasses">Whether what already runs through <paramref name="held"/> does not refuse it either, where it did so: for an upgrade, of which only the new rooms count. A new room elsewhere on the same station or car park is refused.</param>
        /// <param name="passes">Whether an existing volume may run into a room all the same (a tunnel whose mouth is at a bridge's end), or null for none.</param>
        public static SitingVerdict Judge(IReadOnlyList<UndergroundVolume> rooms, IReadOnlyList<UndergroundVolume> existing,
            IReadOnlyList<UndergroundVolume> held = null, bool heldPasses = false, Func<UndergroundVolume, UndergroundVolume, bool> passes = null)
        {
            var verdict = new SitingVerdict();
            if (rooms == null || rooms.Count == 0 || existing == null || existing.Count == 0) return verdict;

            HashSet<int> before = null; // looked up, never walked
            var one = new UndergroundVolume[1];
            foreach (Clash c in ClashCheck.Find(rooms, existing))
            {
                ClashAction action = Action(c.Owner.Kind);
                if (action == ClashAction.Ignore) continue;
                bool stood = false;
                if (held != null && held.Count > 0 && (action == ClashAction.Relocate || heldPasses))
                {
                    if (before == null)
                    {
                        before = new HashSet<int>();
                        foreach (Clash h in ClashCheck.Find(held, existing)) before.Add(h.Index);
                    }

                    stood = before.Contains(c.Index);
                }

                if (action == ClashAction.Relocate)
                {
                    if (stood) continue;
                    verdict.Relocated++;
                    verdict.RelocateLength += c.Length + 2f * ClashCheck.RelocateTransition;
                    continue;
                }

                UndergroundVolume there = existing[c.Index];
                one[0] = there;
                for (int r = 0; r < rooms.Count; r++)
                {
                    if (passes != null && passes(there, rooms[r])) continue;
                    if (ClashCheck.Find(rooms[r], one).Count == 0) continue;
                    if (stood && OnlyWhereItStood(there, rooms[r], held)) continue;
                    InTheWay entry = verdict.Blocking.Find(w => w.Room == r && w.Owner.Kind == there.Owner.Kind && w.Owner.Id == there.Owner.Id);
                    if (entry == null) verdict.Blocking.Add(entry = new InTheWay { Owner = there.Owner, Room = r });
                    entry.Volumes.Add(there);
                }
            }

            foreach (InTheWay w in verdict.Blocking)
            {
                w.At = Meeting(rooms[w.Room], w.Volumes[w.Volumes.Count / 2]);
                w.HalfWidth = w.Volumes[0].HalfWidth;
            }

            verdict.RelocateCents = (long)Math.Round(verdict.RelocateLength) * ClashCheck.RelocatePerMetreCents;
            return verdict;
        }

        /// <summary>
        /// The other way round (#2006): what cannot be moved in the way of a new tunnel (<paramref name="tunnel"/>, its
        /// pieces in order), one entry for each thing, in the index's order. <see cref="InTheWay.Room"/> is the tunnel's
        /// piece in the middle of the stretch that meets it, and <see cref="InTheWay.At"/> lies on that piece's axis, or at the edge of what it meets.
        /// <paramref name="margin"/> is the ground the tunnel needs round it, as in <see cref="ClashCheck.Find(IReadOnlyList{UndergroundVolume}, IReadOnlyList{UndergroundVolume}, float)"/>.
        /// </summary>
        public static List<InTheWay> Along(IReadOnlyList<UndergroundVolume> tunnel, IReadOnlyList<UndergroundVolume> existing, float margin = 0f)
        {
            var found = new List<InTheWay>();
            var meet = new List<List<(int piece, int volume)>>();
            foreach (Clash c in ClashCheck.Find(tunnel, existing, margin))
            {
                if (c.Owner.Kind == UndergroundKind.UtilityLine) continue;
                UndergroundVolume there = existing[c.Index];
                int k = found.FindIndex(w => w.Owner.Kind == there.Owner.Kind && w.Owner.Id == there.Owner.Id);
                if (k < 0)
                {
                    k = found.Count;
                    found.Add(new InTheWay { Owner = there.Owner });
                    meet.Add(new List<(int piece, int volume)>());
                }

                found[k].Volumes.Add(there);
                foreach (Clash m in ClashCheck.Find(there, tunnel, margin)) meet[k].Add((m.Index, c.Index));
            }

            for (int k = 0; k < found.Count; k++)
            {
                InTheWay w = found[k];
                if (meet[k].Count == 0)
                {
                    // Only the corners' rounding of the ground asked for reaches it: marked where it is itself.
                    UndergroundVolume v = w.Volumes[0];
                    (w.At, w.HalfWidth) = ((v.A + v.B) * 0.5f, v.HalfWidth);
                    continue;
                }

                meet[k].Sort();
                (int piece, int volume) = meet[k][meet[k].Count / 2];
                w.Room = piece;
                w.At = Meeting(existing[volume], tunnel[piece]);
                w.HalfWidth = tunnel[piece].HalfWidth;
            }

            return found;
        }

        /// <summary>
        /// Whether a volume runs into a new room only over the places of the rooms it ran through before (seen from above,
        /// <see cref="SamePlace"/> round them): one station box is one volume, so a pile it touched before does not let
        /// another through its far end.
        /// </summary>
        static bool OnlyWhereItStood(in UndergroundVolume there, in UndergroundVolume room, IReadOnlyList<UndergroundVolume> held)
        {
            var one = new[] { there };
            var places = new List<Vector2[]>();
            foreach (UndergroundVolume h in held)
            {
                if (ClashCheck.Find(h, one).Count > 0) places.Add(Plan(h, SamePlace));
            }

            // Piece by piece, as the check cuts it: a volume that slopes is in the room's way only where it is as high.
            int pieces = Math.Max(1, (int)Math.Ceiling(there.Length / ClashCheck.PieceLength));
            for (int s = 0; s < pieces; s++)
            {
                var piece = new UndergroundVolume(there.Owner, Vector3.Lerp(there.A, there.B, s / (float)pieces), Vector3.Lerp(there.A, there.B, (s + 1) / (float)pieces),
                    there.HalfWidth, there.HalfHeight, there.CrownRise);
                one[0] = piece;
                if (ClashCheck.Find(room, one).Count == 0) continue;
                var shared = new List<Vector2>(Plan(piece, 0f));
                Vector2[] over = Plan(room, 0f);
                for (int k = 0; k < 4; k++) shared = Side(shared, over[k], over[(k + 1) & 3], inside: true);
                var left = new List<List<Vector2>> { shared };
                foreach (Vector2[] place in places)
                {
                    var rest = new List<List<Vector2>>();
                    foreach (List<Vector2> part in left)
                    {
                        List<Vector2> within = part;
                        for (int k = 0; k < 4; k++)
                        {
                            List<Vector2> beyond = Side(within, place[k], place[(k + 1) & 3], inside: false);
                            if (Area(beyond) > Sliver) rest.Add(beyond);
                            within = Side(within, place[k], place[(k + 1) & 3], inside: true);
                        }
                    }

                    left = rest;
                }

                foreach (List<Vector2> part in left)
                {
                    if (Area(part) > Sliver) return false;
                }
            }

            return true;
        }

        /// <summary>Square metres that are rounding, not ground.</summary>
        const float Sliver = 0.01f;

        /// <summary>A volume from above: its four corners in turn, <paramref name="margin"/> metres wider on every side.</summary>
        static Vector2[] Plan(in UndergroundVolume v, float margin)
        {
            Vector2 a = Flat(v.A), along = Flat(v.B) - a;
            float length = along.Length();
            along = length > 1e-4f ? along / length : Vector2.UnitY;
            Vector2 across = new Vector2(along.Y, -along.X) * (v.HalfWidth + margin), from = a - along * margin, to = a + along * (length + margin);
            return new[] { from - across, from + across, to + across, to - across };
        }

        /// <summary>The part of a convex outline on one side of the line through an edge of a <see cref="Plan"/>: the plan's own side, or the other.</summary>
        static List<Vector2> Side(List<Vector2> outline, Vector2 a, Vector2 b, bool inside)
        {
            var part = new List<Vector2>(outline.Count + 1);
            Vector2 edge = b - a;
            float Beside(Vector2 p) => (edge.X * (p.Y - a.Y) - edge.Y * (p.X - a.X)) * (inside ? 1f : -1f);
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 p = outline[i], q = outline[(i + 1) % outline.Count];
                float d = Beside(p), e = Beside(q);
                if (d >= 0f) part.Add(p);
                if (d > 0f && e < 0f || d < 0f && e > 0f) part.Add(p + (q - p) * (d / (d - e)));
            }

            return part;
        }

        static float Area(List<Vector2> outline)
        {
            float twice = 0f;
            if (outline.Count < 3) return 0f;
            Vector2 o = outline[0]; // from a corner of it: far from the map's middle the sums keep their digits
            for (int i = 1; i + 1 < outline.Count; i++)
            {
                Vector2 p = outline[i] - o, q = outline[i + 1] - o;
                twice += p.X * q.Y - p.Y * q.X;
            }

            return Math.Abs(twice) * 0.5f;
        }

        /// <summary>
        /// Where a volume runs into a room: the middle of the stretch of its axis over the room, or, when only its side
        /// reaches in, the point of the room's edge nearest that; at the height of its axis.
        /// </summary>
        public static Vector3 Meeting(in UndergroundVolume room, in UndergroundVolume there)
        {
            Vector2 a = Flat(room.A), axis = Flat(room.B) - a;
            float length = axis.Length();
            axis = length > 1e-4f ? axis / length : Vector2.UnitY;
            var across = new Vector2(axis.Y, -axis.X);
            Vector2 middle = a + axis * (length * 0.5f), half = new Vector2(length * 0.5f, room.HalfWidth);

            // The volume's axis in the room's own directions (x along it, y across), cut to the room widened by its half width.
            Vector2 p = Local(Flat(there.A) - middle, axis, across), q = Local(Flat(there.B) - middle, axis, across), d = q - p;
            float from = 0f, to = 1f;
            bool over = Cut(p.X, d.X, half.X + there.HalfWidth, ref from, ref to) && Cut(p.Y, d.Y, half.Y + there.HalfWidth, ref from, ref to);
            float t = over ? (from + to) * 0.5f : d.LengthSquared() > 1e-6f ? Clamp(-Vector2.Dot(p, d) / d.LengthSquared(), 0f, 1f) : 0f;
            Vector2 at = p + d * t;
            at = new Vector2(Clamp(at.X, -half.X, half.X), Clamp(at.Y, -half.Y, half.Y));
            Vector2 world = middle + axis * at.X + across * at.Y;
            return new Vector3(world.X, there.A.Y + (there.B.Y - there.A.Y) * t, world.Y);
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.X, v.Z);

        static Vector2 Local(Vector2 v, Vector2 axis, Vector2 across) => new Vector2(Vector2.Dot(v, axis), Vector2.Dot(v, across));

        static float Clamp(float v, float min, float max) => Math.Max(min, Math.Min(max, v));

        /// <summary>Narrows a stretch of a line (from <paramref name="p"/>, changing by <paramref name="d"/> along it) to where it is within ±<paramref name="half"/>; false when it never is.</summary>
        static bool Cut(float p, float d, float half, ref float from, ref float to)
        {
            if (Math.Abs(d) < 1e-6f) return Math.Abs(p) <= half;
            float t0 = (-half - p) / d, t1 = (half - p) / d;
            from = Math.Max(from, Math.Min(t0, t1));
            to = Math.Min(to, Math.Max(t0, t1));
            return from <= to;
        }
    }
}
