using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// How light it is in a tunnel (#1679): the daylight that comes in from the mouths fades with the way to them, and
    /// the lamps keep a level of their own, day and night. The shaders have the same figures (TunnelLight.hlsl).
    /// </summary>
    public static class TunnelLight
    {
        /// <summary>The daylight falls to 37 % over this many metres: what an eye used to the dark still makes of it, not a light meter.</summary>
        public const float FadeLength = 18f;

        /// <summary>Light of a lit tunnel, against 1 for a grey surface in the shade of a clear day, and of an unlit one.</summary>
        public const float LampLevel = 0.42f, DarkLevel = 0.015f;

        /// <summary>The lamps' light grows over the first metres inside, so there is no hard edge at the mouth at night.</summary>
        public const float LampsFrom = 8f;

        /// <summary>How bright the lamps are against a road tunnel's: people on foot want to see each other's faces, and no dark corners.</summary>
        public static float Lamps(TunnelUse use) => use == TunnelUse.FootCycle ? 1.9f : 1f;

        /// <summary>The share of the daylight left <paramref name="metres"/> from the nearest mouth.</summary>
        public static float Daylight(float metres) => (float)Math.Exp(-Math.Max(0f, metres) / FadeLength);

        /// <summary>The light there, <paramref name="outside"/> being the light in the open now, <paramref name="lamps"/> as <see cref="Lamps"/> says.</summary>
        public static float Level(float metres, float outside, bool lit, float lamps = 1f) =>
            Math.Max(outside * Daylight(metres), Math.Max(DarkLevel, (lit ? LampLevel * lamps : 0f) * Math.Min(1f, Math.Max(0f, metres) / LampsFrom)));
    }

    /// <summary>One vertex of a bore's inside.</summary>
    public struct InsideVertex
    {
        public Vector3 Position, Normal;

        /// <summary>Colour; w is 1 for a burning lamp, and minus the length of the lining's rings on a wall that shows them, else 0.</summary>
        public Vector4 Colour;

        /// <summary>Metres to the nearest daylight, metres along the bore, how bright its lamps are (0: they do not burn, 1 a road tunnel's), and metres between them.</summary>
        public Vector4 Light;

        /// <summary>Where it is in the bore's cross-section (x to the right, y over the running surface), and where the lamps hang there (<see cref="TunnelInsides.LampPlace"/>).</summary>
        public Vector4 Place;
    }

    /// <summary>
    /// A straight piece of bore in which everything is darkened: its two ends (running surface, and metres to the
    /// daylight), the level directions square to the planes it ends at, its half width at both, floor and roof, and how bright its lamps are.
    /// </summary>
    public struct DarkCell
    {
        public Vector4 A, B;
        public Vector2 NormalA, NormalB;
        public float HalfWidth, HalfWidthB, Floor, Roof, Lamps;

        /// <summary>Metres along the bore at both ends, metres between its lamps, and where they hang in its cross-section (<see cref="TunnelInsides.LampPlace"/>); no spacing where their light is even.</summary>
        public float AlongA, AlongB, Spacing;
        public Vector2 Lamp;
    }

    /// <summary>The inside of bores, section by section, so only those near the camera are ever built (#1679). Unity-free.</summary>
    public static partial class TunnelInsides
    {
        /// <summary>Length of a section, metres.</summary>
        public const float SectionLength = 120f;

        const float Station = 10f;
        const int Arc = 12;

        static readonly Vector4 s_Wall = new Vector4(0.62f, 0.61f, 0.58f, 0f), s_Panel = new Vector4(0.80f, 0.80f, 0.77f, 0f), s_Roof = new Vector4(0.40f, 0.40f, 0.39f, 0f);
        static readonly Vector4 s_Stone = new Vector4(0.50f, 0.46f, 0.40f, 0f), s_Floor = new Vector4(0.30f, 0.30f, 0.29f, 0f), s_Walk = new Vector4(0.52f, 0.52f, 0.50f, 0f);
        static readonly Vector4 s_Tile = new Vector4(0.90f, 0.89f, 0.84f, 0f), s_Ceiling = new Vector4(0.92f, 0.92f, 0.90f, 0f), s_Band = new Vector4(0.16f, 0.50f, 0.56f, 0f);
        static readonly Vector4 s_Paving = new Vector4(0.58f, 0.55f, 0.50f, 0f), s_Riser = new Vector4(0.40f, 0.40f, 0.39f, 0f);
        static readonly Vector4 s_Lamp = new Vector4(1f, 0.88f, 0.66f, 1f), s_LampOff = new Vector4(0.45f, 0.45f, 0.42f, 0f);

        public static int Sections(TunnelBore bore) => Math.Max(1, (int)Math.Ceiling(bore.Length / SectionLength - 0.01f));

        /// <summary>The stretch of a bore a section covers.</summary>
        public static (float from, float to) Range(TunnelBore bore, int section)
        {
            float each = bore.Length / Sections(bore);
            return (each * section, each * (section + 1));
        }

        /// <summary>One cross-section on the way: where, which way is right there, and how far to the daylight.</summary>
        struct Ring
        {
            public Vector3 At;
            public Vector3 Right;
            public float Along, Daylight;
            public BoreOutline Outline;
            public Vector2 Lamp;
        }

        /// <summary>The cross-sections between two places, at every bend and not further apart than <see cref="Station"/>. The bends' are square to the mean direction.</summary>
        static List<Ring> Stations(TunnelBore bore, float from, float to)
        {
            var places = new List<float> { from, to };
            foreach (float a in bore.Along)
            {
                if (a > from + 0.2f && a < to - 0.2f) places.Add(a);
            }

            // The second deck's ends, and its ramps'.
            void End(float a)
            {
                if (a > from + 0.01f && a < to - 0.01f) places.Add(a);
            }

            if (bore.DeckTo > 0f)
            {
                End(bore.DeckFrom);
                End(bore.DeckTo);
            }

            foreach (DeckRamp r in bore.Ramps ?? Array.Empty<DeckRamp>())
            {
                End(r.From);
                End(r.To);
            }

            places.Sort();
            for (int i = places.Count - 1; i > 0; i--)
            {
                float gap = places[i] - places[i - 1];
                int n = (int)Math.Ceiling(gap / Station - 0.01f);
                for (int k = n - 1; k > 0; k--) places.Insert(i, places[i - 1] + gap * k / n);
            }

            var rings = new List<Ring>(places.Count);
            foreach (float d in places)
            {
                Vector3 p = bore.At(d, out _);
                // A closed ring goes on where it starts.
                bore.At(bore.Closed && d < 0.05f ? bore.Length : Math.Max(0f, d - 0.05f), out Vector2 before);
                bore.At(bore.Closed && d > bore.Length - 0.05f ? 0f : Math.Min(bore.Length, d + 0.05f), out Vector2 after);
                Vector2 way = before + after;
                way = way.LengthSquared() > 1e-4f ? Vector2.Normalize(way) : after;
                rings.Add(new Ring { At = p, Right = new Vector3(way.Y, 0f, -way.X), Along = d, Daylight = TunnelBoreRegistry.ToDaylight(bore, d), Outline = bore.OutlineAt(d), Lamp = LampPlace(bore, d) });
            }

            return rings;
        }

        /// <summary>The parts of a stretch that have a lining of their own (<see cref="TunnelBore.Gaps"/> left out).</summary>
        static IEnumerable<(float from, float to)> Lined(TunnelBore bore, float from, float to)
        {
            if (bore.Gaps == null || bore.Gaps.Length == 0)
            {
                yield return (from, to);
                yield break;
            }

            var gaps = new List<(float From, float To)>(bore.Gaps);
            gaps.Sort((a, b) => a.From.CompareTo(b.From));
            float at = from;
            foreach ((float gapFrom, float gapTo) in gaps)
            {
                if (gapTo <= at || gapFrom >= to) continue;
                if (gapFrom - at > 0.1f) yield return (at, gapFrom);
                at = Math.Max(at, gapTo);
            }

            if (to - at > 0.1f) yield return (at, to);
        }

        /// <summary>Lining, floor, walkways and lamps between two places of a bore, as triangles (three vertices each) seen from inside.</summary>
        public static void Build(TunnelBore bore, float from, float to, List<InsideVertex> into)
        {
            foreach ((float a, float b) in Lined(bore, from, to))
            {
                List<Ring> rings = Stations(bore, a, b);
                for (int i = 1; i < rings.Count; i++) Piece(bore, rings[i - 1], rings[i], into);
                Lamps(bore, a, b, into);
                if (bore.Closed) continue;
                if (a <= 0.01f) Finish(bore, false, rings[0], into);
                if (b >= bore.Length - 0.01f) Finish(bore, true, rings[rings.Count - 1], into);
            }

            Columns(bore, from, to, into);
        }

        /// <summary>A bore's end: a wall where it goes no further, and round the next bore where that is smaller.</summary>
        static void Finish(TunnelBore bore, bool atEnd, in Ring r, List<InsideVertex> into)
        {
            if (Blind(bore, atEnd)) Cap(bore, r, atEnd ? -1f : 1f, into);
            else if (TunnelBoreRegistry.TryNext(bore, atEnd, out TunnelBore next, out bool nextAtEnd)) Collar(bore, r, atEnd ? -1f : 1f, next, nextAtEnd, into);
        }

        static bool Blind(TunnelBore bore, bool atEnd) => bore.Room || !(atEnd ? bore.End.Open : bore.Start.Open) && !TunnelBoreRegistry.TryNext(bore, atEnd, out _, out _);

        static void Piece(TunnelBore bore, in Ring a, in Ring b, List<InsideVertex> into)
        {
            BoreOutline o = a.Outline, p = b.Outline;
            float floorA = Math.Max(bore.FloorLevel, o.Floor), floorB = Math.Max(bore.FloorLevel, p.Floor);
            List<Vector2> from = o.Ring(Arc), to = p.Ring(Arc);
            if (to.Count != from.Count) to = from;
            for (int i = 0; i < from.Count; i++)
            {
                int j = (i + 1) % from.Count;
                Vector2 pa = from[i], qa = from[j], pb = to[i], qb = to[j];
                if (Math.Max(pa.Y, qa.Y) <= floorA + 1e-3f || (qa - pa).LengthSquared() < 1e-6f) continue;
                Vector2 inward = Vector2.Normalize(new Vector2(-(qa.Y - pa.Y), qa.X - pa.X));
                // The ring's middle, all dug out.
                if (bore.OpenLeft && inward.X > 0.5f && pa.X < 0f && qa.X < 0f) continue;
                Quad(bore, a, b, pa, qa, pb, qb, inward, WallColour(bore, (pa.Y + qa.Y) * 0.5f, inward), into);
            }

            if (bore.Use == TunnelUse.FootCycle)
            {
                // A band of coloured tiles along both walls.
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = side * (o.HalfWidthAt(BandFrom) - 0.012f);
                    if (o.SpringTop > BandTo) Quad(bore, a, b, new Vector2(x, BandFrom), new Vector2(x, BandTo), new Vector2(-side, 0f), s_Band, into);
                }
            }

            Deck(bore, a, b, into);
            Ramp(bore, a, b, into);
            float chordA = o.HalfWidthAt(floorA + 0.001f), chordB = p.HalfWidthAt(floorB + 0.001f);
            Quad(bore, a, b, new Vector2(-chordA, floorA), new Vector2(chordA, floorA), new Vector2(-chordB, floorB), new Vector2(chordB, floorB), Vector2.UnitY, bore.Use == TunnelUse.FootCycle ? s_Paving : s_Floor, into);
            for (int side = -1; side <= 1; side += 2)
            {
                if (!(side < 0 ? bore.WalkwayLeft : bore.WalkwayRight)) continue;
                float wall = o.HalfWidthAt(Math.Max(bore.WalkwayHeight, floorA + 0.01f)) * side, edge = wall - side * bore.WalkwayWidth;
                if (Stairs(bore, a, b, edge, wall, floorA, side, into)) continue;
                Quad(bore, a, b, new Vector2(edge, bore.WalkwayHeight), new Vector2(wall, bore.WalkwayHeight), Vector2.UnitY, s_Walk, into);
                Quad(bore, a, b, new Vector2(edge, floorA), new Vector2(edge, bore.WalkwayHeight), new Vector2(-side, 0f), s_Walk, into);
            }

            Lines(bore, a, b, into);   // the cables and pipes it carries, along its walls (#1745)
        }

        /// <summary>From this slope the walkway is stairs, their steps this high, metres.</summary>
        const float StairsFrom = 0.12f, StepHeight = 0.18f;

        /// <summary>Where the coloured band runs along a foot tunnel's walls, metres over the paving.</summary>
        const float BandFrom = 1.0f, BandTo = 1.3f;

        /// <summary>A walkway beside a steep track: level steps, their fronts, and the side of the flight.</summary>
        static bool Stairs(TunnelBore bore, in Ring a, in Ring b, float edge, float wall, float floor, int side, List<InsideVertex> into)
        {
            float run = b.Along - a.Along, rise = b.At.Y - a.At.Y;
            if (run < 0.1f || Math.Abs(rise) < StairsFrom * run) return false;
            int steps = Math.Max(1, (int)Math.Round(Math.Abs(rise) / StepHeight));
            float height = bore.WalkwayHeight;
            for (int i = 0; i < steps; i++)
            {
                Ring p = Between(a, b, i / (float)steps), q = Between(a, b, (i + 1) / (float)steps);
                // Each step lies at the height of its upper end.
                float top = Math.Max(p.At.Y, q.At.Y) + height, yp = top - p.At.Y, yq = top - q.At.Y;
                Quad(bore, p, q, new Vector2(edge, yp), new Vector2(wall, yp), new Vector2(edge, yq), new Vector2(wall, yq), Vector2.UnitY, s_Walk, into);
                Quad(bore, p, q, new Vector2(edge, floor), new Vector2(edge, yp), new Vector2(edge, floor), new Vector2(edge, yq), new Vector2(-side, 0f), s_Walk, into);
                bool up = rise > 0f;
                Ring front = up ? p : q;
                float low = height;
                End(bore, front, new Vector2(Math.Min(edge, wall), low), new Vector2(Math.Max(edge, wall), up ? yp : yq), up ? -1f : 1f, s_Riser, into);
            }

            return true;
        }

        static Ring Between(in Ring a, in Ring b, float t) => new Ring
        {
            At = Vector3.Lerp(a.At, b.At, t), Right = Vector3.Normalize(Vector3.Lerp(a.Right, b.Right, t)), Along = a.Along + (b.Along - a.Along) * t,
            Daylight = Math.Min(a.Daylight, 1e5f) + (Math.Min(b.Daylight, 1e5f) - Math.Min(a.Daylight, 1e5f)) * t, Outline = a.Outline,
        };

        /// <summary>
        /// A second deck across the bore: its underside, over the lower road, and its surface, each a little within the
        /// slab, for whoever draws the road on it draws that road's own surface and underside. Its ends are closed.
        /// </summary>
        static void Deck(TunnelBore bore, in Ring a, in Ring b, List<InsideVertex> into)
        {
            if (!bore.HasDeckAt((a.Along + b.Along) * 0.5f)) return;
            float low = bore.DeckUnder + DeckWithin, high = Math.Max(low, bore.DeckTop - DeckWithin);
            float under = bore.Outline.HalfWidthAt(low), top = bore.Outline.HalfWidthAt(high);
            Quad(bore, a, b, new Vector2(-under, low), new Vector2(under, low), -Vector2.UnitY, s_Roof, into);
            Quad(bore, a, b, new Vector2(-top, high), new Vector2(top, high), Vector2.UnitY, s_Floor, into);
            if (!(bore.DeckTo > 0f)) return;
            if (bore.DeckFrom > 0.01f && Math.Abs(a.Along - bore.DeckFrom) < 0.01f) End(bore, a, new Vector2(-under, low), new Vector2(under, high), -1f, s_Roof, into);
            if (bore.DeckTo < bore.Length - 0.01f && Math.Abs(b.Along - bore.DeckTo) < 0.01f) End(bore, b, new Vector2(-under, low), new Vector2(under, high), 1f, s_Roof, into);
        }

        /// <summary>How far the drawn slab lies within the real one, above and below, metres.</summary>
        const float DeckWithin = 0.06f;

        /// <summary>The parapet between two roads where the upper one has climbed, metres over its surface (estimate).</summary>
        const float Parapet = 0.9f;

        /// <summary>
        /// The side of the upper road's ramp: a wall from the lower road's floor to a parapet over the upper one, and
        /// where the ramp has reached the deck a wall across under it, so nobody looks into the hollow.
        /// </summary>
        static void Ramp(TunnelBore bore, in Ring a, in Ring b, List<InsideVertex> into)
        {
            if (!bore.TryRamp((a.Along + b.Along) * 0.5f, out DeckRamp r)) return;
            float floor = Math.Max(bore.FloorLevel, bore.Outline.Floor), ua = r.UpAt(a.Along), ub = r.UpAt(b.Along), near = r.Edge - r.Side * r.Wall;
            Quad(bore, a, b, new Vector2(near, floor), new Vector2(near, ua + Parapet), new Vector2(near, floor), new Vector2(near, ub + Parapet), new Vector2(-r.Side, 0f), s_Wall, into);
            Quad(bore, a, b, new Vector2(r.Edge, ua - 0.1f), new Vector2(r.Edge, ua + Parapet), new Vector2(r.Edge, ub - 0.1f), new Vector2(r.Edge, ub + Parapet), new Vector2(r.Side, 0f), s_Wall, into);
            Quad(bore, a, b, new Vector2(near, ua + Parapet), new Vector2(r.Edge, ua + Parapet), new Vector2(near, ub + Parapet), new Vector2(r.Edge, ub + Parapet), Vector2.UnitY, s_Walk, into);
            Shut(bore, a, r, ua, near, floor, Math.Abs(a.Along - r.From) < 0.01f, 1f, into);
            Shut(bore, b, r, ub, near, floor, Math.Abs(b.Along - r.To) < 0.01f, -1f, into);
        }

        /// <summary>The ends of a ramp: under the deck where it has reached it, and the parapet's where there is no more ramp.</summary>
        static void Shut(TunnelBore bore, in Ring at, in DeckRamp r, float up, float near, float floor, bool ends, float into1, List<InsideVertex> into)
        {
            if (!ends) return;
            bool open = into1 > 0f ? bore.Start.Open && at.Along < 0.01f : bore.End.Open && at.Along > bore.Length - 0.01f;
            bool reached = bore.DeckTop > 0f && up > bore.DeckTop - 0.2f;
            if (!open && !reached) return;   // the ramp goes on in the next bore
            // Seen from the mouth's side at an open end, from the deck's side where it has climbed.
            float way = -into1;
            End(bore, at, new Vector2(Math.Min(near, r.Edge), floor), new Vector2(Math.Max(near, r.Edge), up + Parapet), way, s_Wall, into);
            if (!reached) return;
            float wall = r.Side * bore.Outline.HalfWidthAt(Math.Max(floor + 0.01f, bore.DeckUnder * 0.5f));
            End(bore, at, new Vector2(Math.Min(near, wall), floor), new Vector2(Math.Max(near, wall), bore.DeckUnder + DeckWithin), way, s_Wall, into);
        }

        static Vector4 WallColour(TunnelBore bore, float height, Vector2 inward)
        {
            if (bore.Use == TunnelUse.Canal) return s_Stone;
            // Light tiles and a white ceiling: a foot tunnel is to feel safe.
            if (bore.Use == TunnelUse.FootCycle) return inward.Y < -0.5f ? s_Ceiling : s_Tile;
            Vector4 c;
            if (TunnelUses.IsRoad(bore.Use)) c = height < 3.2f && Math.Abs(inward.X) > 0.5f ? s_Panel : inward.Y < -0.5f ? s_Roof : s_Wall;
            else c = s_Wall;
            c.W = -Math.Max(0f, bore.RingLength);
            return c;
        }

        static InsideVertex Vertex(TunnelBore bore, in Ring r, Vector2 p, Vector2 normal, Vector4 colour) => new InsideVertex
        {
            Position = r.At + r.Right * p.X + new Vector3(0f, p.Y, 0f),
            Normal = r.Right * normal.X + new Vector3(0f, normal.Y, 0f),
            Colour = colour,
            Light = new Vector4(Math.Min(r.Daylight, 1e5f), r.Along, LampsOf(bore), Math.Max(1f, bore.LampSpacing)),
            Place = new Vector4(p.X, p.Y, r.Lamp.X, r.Lamp.Y),
        };

        static float LampsOf(TunnelBore bore) => bore.Lit && bore.LampSpacing > 0f ? TunnelLight.Lamps(bore.Use) : 0f;

        /// <summary>The strip between two cross-sections over the edge from p to q, seen from the side <paramref name="normal"/> points to.</summary>
        static void Quad(TunnelBore bore, in Ring a, in Ring b, Vector2 p, Vector2 q, Vector2 normal, Vector4 colour, List<InsideVertex> into) =>
            Quad(bore, a, b, p, q, p, q, normal, colour, into);

        /// <summary>The same with an edge of its own at each cross-section: from pa to qa, and from pb to qb.</summary>
        static void Quad(TunnelBore bore, in Ring a, in Ring b, Vector2 pa, Vector2 qa, Vector2 pb, Vector2 qb, Vector2 normal, Vector4 colour, List<InsideVertex> into)
        {
            InsideVertex ap = Vertex(bore, a, pa, normal, colour), aq = Vertex(bore, a, qa, normal, colour);
            InsideVertex bp = Vertex(bore, b, pb, normal, colour), bq = Vertex(bore, b, qb, normal, colour);
            Facing(ap, aq, bq, into);
            Facing(ap, bq, bp, into);
        }

        static void Facing(InsideVertex a, InsideVertex b, InsideVertex c, List<InsideVertex> into)
        {
            // Unity draws clockwise faces: the cross product of a left-handed triangle points at the viewer.
            bool turn = Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal) < 0f;
            into.Add(a);
            into.Add(turn ? c : b);
            into.Add(turn ? b : c);
        }

        static void Cap(TunnelBore bore, in Ring r, float inwards, List<InsideVertex> into)
        {
            List<Vector2> ring = r.Outline.Ring(Arc);
            var middle = new Vector2(0f, (r.Outline.Floor + r.Outline.Roof) * 0.5f);
            var way = new Vector3(-r.Right.Z, 0f, r.Right.X) * inwards;
            for (int i = 0; i < ring.Count; i++)
            {
                InsideVertex a = Vertex(bore, r, middle, Vector2.Zero, s_Wall), b = Vertex(bore, r, ring[i], Vector2.Zero, s_Wall), c = Vertex(bore, r, ring[(i + 1) % ring.Count], Vector2.Zero, s_Wall);
                a.Normal = b.Normal = c.Normal = way;
                Facing(a, b, c, into);
            }
        }

        /// <summary>The wall round a smaller bore that goes on from this one's end (a passing place, a wider stretch), seen from this one.</summary>
        static void Collar(TunnelBore bore, in Ring r, float inwards, TunnelBore next, bool nextAtEnd, List<InsideVertex> into)
        {
            const int Rays = 48;
            BoreOutline own = r.Outline, small = next.OutlineAt(nextAtEnd ? next.Length : 0f);
            Vector3 d = next.At(nextAtEnd ? next.Length : 0f, out _) - r.At;
            var shift = new Vector2(Vector3.Dot(d, r.Right), d.Y);
            Vector2 middle = shift + new Vector2(0f, (Math.Max(small.Floor, next.FloorLevel) + small.Roof) * 0.5f);
            if (!own.Contains(middle.X, middle.Y) || Math.Abs(shift.X) > own.HalfWidth) return;
            var way = new Vector3(-r.Right.Z, 0f, r.Right.X) * inwards;
            float Out(BoreOutline o, Vector2 from, Vector2 ray)
            {
                float lo = 0f, hi = 60f;
                for (int i = 0; i < 24; i++)
                {
                    float m = (lo + hi) * 0.5f;
                    if (o.Contains(from.X + ray.X * m, from.Y + ray.Y * m)) lo = m;
                    else hi = m;
                }

                return lo;
            }

            var inner = new Vector2[Rays];
            var outer = new Vector2[Rays];
            bool any = false;
            for (int i = 0; i < Rays; i++)
            {
                double at = 2.0 * Math.PI * (i + 0.5) / Rays;
                var ray = new Vector2((float)Math.Cos(at), (float)Math.Sin(at));
                float far = Out(own, middle, ray), near = Math.Min(far, Out(small, middle - shift, ray));
                inner[i] = middle + ray * near;
                outer[i] = middle + ray * far;
                any |= far - near > 0.05f;
            }

            if (!any) return;
            for (int i = 0; i < Rays; i++)
            {
                int k = (i + 1) % Rays;
                InsideVertex a = Vertex(bore, r, inner[i], Vector2.Zero, s_Wall), b = Vertex(bore, r, outer[i], Vector2.Zero, s_Wall);
                InsideVertex c = Vertex(bore, r, outer[k], Vector2.Zero, s_Wall), e = Vertex(bore, r, inner[k], Vector2.Zero, s_Wall);
                a.Normal = b.Normal = c.Normal = e.Normal = way;
                Facing(a, b, c, into);
                Facing(a, c, e, into);
            }
        }

        /// <summary>The columns of a room that stand by this stretch of its path, from floor to roof.</summary>
        static void Columns(TunnelBore bore, float from, float to, List<InsideVertex> into)
        {
            if (bore.Columns == null) return;
            float h = bore.ColumnHalf;
            foreach (Vector2 c in bore.Columns)
            {
                if (!TunnelBoreRegistry.Project(bore, new Vector3(c.X, bore.Path[0].Y, c.Y), out BoreSpot s, out _) || s.Along < from || s.Along >= to && to < bore.Length) continue;
                Ring r = RingAt(bore, s.Along);
                Ring a = r, b = r;
                Vector3 way = new Vector3(-r.Right.Z, 0f, r.Right.X) * h;
                a.At -= way;
                b.At += way;
                float low = bore.FloorAt(s.Along), high = r.Outline.TopAt(Math.Max(-r.Outline.HalfWidth, Math.Min(r.Outline.HalfWidth, s.Across)));
                Vector2 lo = new Vector2(s.Across - h, low), hi = new Vector2(s.Across + h, high);
                Quad(bore, a, b, lo, new Vector2(lo.X, hi.Y), -Vector2.UnitX, s_Walk, into);
                Quad(bore, a, b, new Vector2(hi.X, lo.Y), hi, Vector2.UnitX, s_Walk, into);
                End(bore, a, lo, hi, -1f, s_Walk, into);
                End(bore, b, lo, hi, 1f, s_Walk, into);
            }
        }

        /// <summary>Half the width, the height and half the length of a lamp under a roof, metres; and of one on a wall, which stands out less and is higher.</summary>
        static readonly Vector3 s_LampSize = new Vector3(0.2f, 0.1f, 0.8f), s_WallLamp = new Vector3(0.07f, 0.28f, 0.6f);

        /// <summary>A row of lamps in a room for each this many metres of its width.</summary>
        const float RowWidth = 7f;

        /// <summary>From this half width a road's bore has two rows of lamps, one over each side, and how far out they hang, as a share of it.</summary>
        const float TwoRowsFrom = 6f, RowOut = 0.45f;

        /// <summary>
        /// Where a lamp hangs in a bore's cross-section, fixed to the lining: under the crown over a road, a path or a
        /// canal, in two rows where a road's bore is wide (<paramref name="both"/>: one as far to the left), high on the
        /// right-hand wall by a track. <paramref name="top"/> is its top, <paramref name="size"/> its measures.
        /// </summary>
        static void Row(TunnelBore bore, in BoreOutline o, out float x, out float top, out bool both, out Vector3 size)
        {
            both = false;
            size = s_LampSize;
            if (TunnelUses.IsRoad(bore.Use) || bore.Use == TunnelUse.FootCycle || bore.Use == TunnelUse.Canal)
            {
                both = TunnelUses.IsRoad(bore.Use) && o.HalfWidth >= TwoRowsFrom;
                x = both ? o.HalfWidth * RowOut : 0f;
                // An arch is lower on the lamp's outer side: there it touches.
                top = o.TopAt(Math.Min(o.HalfWidth, x + s_LampSize.X)) - 0.02f;
                return;
            }

            size = s_WallLamp;
            top = Math.Min(o.SpringTop + o.RoofRise * 0.35f, 3.2f);
            x = o.HalfWidthAt(top) - size.X - 0.02f;
        }

        /// <summary>
        /// Where the lamps hang in a bore's cross-section there, for their light: x to the right and y over the running
        /// surface; x below 0 for two rows, one as far to each side. Zero where the light is even: no lamps, a room with
        /// its rows of them, a bore with two decks.
        /// </summary>
        public static Vector2 LampPlace(TunnelBore bore, float along)
        {
            if (!(bore.LampSpacing > 0.5f) || bore.Room || (bore.DeckTop > bore.DeckUnder && bore.DeckUnder > 0f)) return Vector2.Zero;
            Row(bore, bore.OutlineAt(along), out float x, out float top, out bool both, out Vector3 size);
            return new Vector2(both ? -x : x, top - size.Y);
        }

        /// <summary>The lamps, fixed to the lining (<see cref="Row"/>), and under a second deck. Spaced from the bore's start, so sections agree.</summary>
        static void Lamps(TunnelBore bore, float from, float to, List<InsideVertex> into)
        {
            if (!(bore.LampSpacing > 0.5f)) return;
            Vector4 colour = bore.Lit ? s_Lamp : s_LampOff;
            for (int k = (int)Math.Ceiling((from - bore.LampSpacing * 0.5f) / bore.LampSpacing); ; k++)
            {
                float d = (k + 0.5f) * bore.LampSpacing;
                if (d >= to) break;
                if (d < from) continue;
                BoreOutline o = bore.OutlineAt(d);
                if (bore.Room)
                {
                    int rows = Math.Max(1, (int)Math.Round(2f * o.HalfWidth / RowWidth));
                    for (int i = 0; i < rows; i++)
                    {
                        // Under the roof as high as it is there, an arch being lower at its sides.
                        float at = ((i + 0.5f) / rows * 2f - 1f) * o.HalfWidth, reach = Math.Abs(at) + s_LampSize.X;
                        Lamp(bore, d, at, Math.Min(o.TopAt(Math.Min(reach, o.HalfWidth)), o.TopAt(at)) - 0.02f, s_LampSize, colour, into);
                    }

                    continue;
                }

                Row(bore, o, out float x, out float top, out bool both, out Vector3 size);
                Lamp(bore, d, x, top, size, colour, into);
                if (both) Lamp(bore, d, -x, top, size, colour, into);
                if (bore.HasDeckAt(d)) Lamp(bore, d, 0f, bore.DeckUnder - 0.02f, s_LampSize, colour, into);
            }
        }

        /// <summary>A lamp <paramref name="x"/> to the right, its top at <paramref name="y"/>: its underside, sides and ends.</summary>
        static void Lamp(TunnelBore bore, float along, float x, float y, Vector3 size, Vector4 colour, List<InsideVertex> into)
        {
            Ring a = RingAt(bore, along - size.Z), b = RingAt(bore, along + size.Z);
            Vector2 lo = new Vector2(x - size.X, y - size.Y), hi = new Vector2(x + size.X, y);
            Quad(bore, a, b, lo, new Vector2(hi.X, lo.Y), -Vector2.UnitY, colour, into);
            Quad(bore, a, b, lo, new Vector2(lo.X, hi.Y), -Vector2.UnitX, colour, into);
            Quad(bore, a, b, new Vector2(hi.X, lo.Y), hi, Vector2.UnitX, colour, into);
            End(bore, a, lo, hi, -1f, colour, into);
            End(bore, b, lo, hi, 1f, colour, into);
        }

        static void End(TunnelBore bore, in Ring r, Vector2 lo, Vector2 hi, float way, Vector4 colour, List<InsideVertex> into)
        {
            var normal = new Vector3(-r.Right.Z, 0f, r.Right.X) * way;
            InsideVertex a = Vertex(bore, r, lo, Vector2.Zero, colour), b = Vertex(bore, r, new Vector2(hi.X, lo.Y), Vector2.Zero, colour);
            InsideVertex c = Vertex(bore, r, hi, Vector2.Zero, colour), d = Vertex(bore, r, new Vector2(lo.X, hi.Y), Vector2.Zero, colour);
            a.Normal = b.Normal = c.Normal = d.Normal = normal;
            Facing(a, b, c, into);
            Facing(a, c, d, into);
        }

        static Ring RingAt(TunnelBore bore, float along)
        {
            along = Math.Max(0f, Math.Min(bore.Length, along));
            Vector3 p = bore.At(along, out Vector2 way);
            return new Ring { At = p, Right = new Vector3(way.Y, 0f, -way.X), Along = along, Daylight = TunnelBoreRegistry.ToDaylight(bore, along), Outline = bore.OutlineAt(along), Lamp = LampPlace(bore, along) };
        }

        /// <summary>The cells that darken what is inside a stretch of bore: they meet at the bends' planes, so no place is in two of them.</summary>
        public static void Dark(TunnelBore bore, float from, float to, List<DarkCell> into)
        {
            foreach ((float a, float b) in Lined(bore, from, to))
            {
                List<Ring> rings = Stations(bore, a, b);
                for (int i = 1; i < rings.Count; i++)
                {
                    Ring p = rings[i - 1], q = rings[i];
                    into.Add(new DarkCell
                    {
                        A = new Vector4(p.At, Math.Min(p.Daylight, 1e5f)), B = new Vector4(q.At, Math.Min(q.Daylight, 1e5f)),
                        NormalA = new Vector2(-p.Right.Z, p.Right.X), NormalB = new Vector2(-q.Right.Z, q.Right.X),
                        HalfWidth = p.Outline.HalfWidth + 0.1f, HalfWidthB = q.Outline.HalfWidth + 0.1f, Floor = Math.Min(bore.FloorLevel, Math.Min(p.Outline.Floor, q.Outline.Floor)) - 0.3f,
                        Roof = Math.Max(p.Outline.Roof, q.Outline.Roof) + 0.1f, Lamps = LampsOf(bore),
                        AlongA = p.Along, AlongB = q.Along, Spacing = p.Lamp.Y > 0f && q.Lamp.Y > 0f ? bore.LampSpacing : 0f, Lamp = (p.Lamp + q.Lamp) * 0.5f,
                    });
                }
            }

            if (from <= 0.01f) Hood(bore, false, into);
            if (to >= bore.Length - 0.01f) Hood(bore, true, into);
        }

        /// <summary>The track under an entrance's hood, before the mouth.</summary>
        static void Hood(TunnelBore bore, bool atEnd, List<DarkCell> into)
        {
            TunnelMouth mouth = atEnd ? bore.End : bore.Start;
            if (!mouth.Open || !(mouth.Covered > 0.5f)) return;
            Vector3 at = bore.At(atEnd ? bore.Length : 0f, out Vector2 way);
            if (atEnd) way = -way;
            into.Add(new DarkCell
            {
                A = new Vector4(at.X - way.X * mouth.Covered, at.Y, at.Z - way.Y * mouth.Covered, 0f), B = new Vector4(at, mouth.Covered), NormalA = way, NormalB = way,
                HalfWidth = bore.Outline.HalfWidth * TunnelEntrances.HoodWider + 0.1f, HalfWidthB = bore.Outline.HalfWidth * TunnelEntrances.HoodWider + 0.1f, Floor = -0.6f, Roof = bore.Outline.Roof + bore.Outline.HalfWidth * (TunnelEntrances.HoodWider - 1f) + 0.1f,
            });
        }
    }
}
