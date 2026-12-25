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

        /// <summary>The share of the daylight left <paramref name="metres"/> from the nearest mouth.</summary>
        public static float Daylight(float metres) => (float)Math.Exp(-Math.Max(0f, metres) / FadeLength);

        /// <summary>The light there, <paramref name="outside"/> being the light in the open now.</summary>
        public static float Level(float metres, float outside, bool lit) =>
            Math.Max(outside * Daylight(metres), Math.Max(DarkLevel, (lit ? LampLevel : 0f) * Math.Min(1f, Math.Max(0f, metres) / LampsFrom)));
    }

    /// <summary>One vertex of a bore's inside.</summary>
    public struct InsideVertex
    {
        public Vector3 Position, Normal;

        /// <summary>Colour; w is 1 for a burning lamp, and minus the length of the lining's rings on a wall that shows them, else 0.</summary>
        public Vector4 Colour;

        /// <summary>Metres to the nearest daylight, metres along the bore, 1 when its lamps burn, and metres between them.</summary>
        public Vector4 Light;
    }

    /// <summary>
    /// A straight piece of bore in which everything is darkened: its two ends (running surface, and metres to the
    /// daylight), the level directions square to the planes it ends at, its half width, floor and roof, and whether its lamps burn.
    /// </summary>
    public struct DarkCell
    {
        public Vector4 A, B;
        public Vector2 NormalA, NormalB;
        public float HalfWidth, Floor, Roof;
        public bool Lit;
    }

    /// <summary>The inside of bores, section by section, so only those near the camera are ever built (#1679). Unity-free.</summary>
    public static class TunnelInsides
    {
        /// <summary>Length of a section, metres.</summary>
        public const float SectionLength = 120f;

        const float Station = 10f;
        const int Arc = 12;

        static readonly Vector4 s_Wall = new Vector4(0.62f, 0.61f, 0.58f, 0f), s_Panel = new Vector4(0.80f, 0.80f, 0.77f, 0f), s_Roof = new Vector4(0.40f, 0.40f, 0.39f, 0f);
        static readonly Vector4 s_Stone = new Vector4(0.50f, 0.46f, 0.40f, 0f), s_Floor = new Vector4(0.30f, 0.30f, 0.29f, 0f), s_Walk = new Vector4(0.52f, 0.52f, 0.50f, 0f);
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
        }

        /// <summary>The cross-sections between two places, at every bend and not further apart than <see cref="Station"/>. The bends' are square to the mean direction.</summary>
        static List<Ring> Stations(TunnelBore bore, float from, float to)
        {
            var places = new List<float> { from, to };
            foreach (float a in bore.Along)
            {
                if (a > from + 0.2f && a < to - 0.2f) places.Add(a);
            }

            // The second deck's ends.
            if (bore.DeckTo > 0f)
            {
                foreach (float a in new[] { bore.DeckFrom, bore.DeckTo })
                {
                    if (a > from + 0.01f && a < to - 0.01f) places.Add(a);
                }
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
                bore.At(Math.Max(0f, d - 0.05f), out Vector2 before);
                bore.At(Math.Min(bore.Length, d + 0.05f), out Vector2 after);
                Vector2 way = before + after;
                way = way.LengthSquared() > 1e-4f ? Vector2.Normalize(way) : after;
                rings.Add(new Ring { At = p, Right = new Vector3(way.Y, 0f, -way.X), Along = d, Daylight = TunnelBoreRegistry.ToDaylight(bore, d) });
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
                if (a <= 0.01f && Blind(bore, false)) Cap(bore, rings[0], 1f, into);
                if (b >= bore.Length - 0.01f && Blind(bore, true)) Cap(bore, rings[rings.Count - 1], -1f, into);
            }
        }

        static bool Blind(TunnelBore bore, bool atEnd) => bore.Room || !(atEnd ? bore.End.Open : bore.Start.Open) && !TunnelBoreRegistry.TryNext(bore, atEnd, out _, out _);

        static void Piece(TunnelBore bore, in Ring a, in Ring b, List<InsideVertex> into)
        {
            BoreOutline o = bore.Outline;
            float floor = Math.Max(bore.FloorLevel, o.Floor);
            List<Vector2> ring = o.Ring(Arc);
            for (int i = 0; i < ring.Count; i++)
            {
                Vector2 p = ring[i], q = ring[(i + 1) % ring.Count];
                if (Math.Max(p.Y, q.Y) <= floor + 1e-3f || (q - p).LengthSquared() < 1e-6f) continue;
                Vector2 inward = Vector2.Normalize(new Vector2(-(q.Y - p.Y), q.X - p.X));
                Vector4 colour = WallColour(bore, (p.Y + q.Y) * 0.5f, inward);
                Quad(bore, a, b, p, q, inward, colour, into);
            }

            Deck(bore, a, b, into);
            float chord = o.HalfWidthAt(floor + 0.001f);
            Quad(bore, a, b, new Vector2(-chord, floor), new Vector2(chord, floor), Vector2.UnitY, s_Floor, into);
            for (int side = -1; side <= 1; side += 2)
            {
                if (!(side < 0 ? bore.WalkwayLeft : bore.WalkwayRight)) continue;
                float wall = o.HalfWidthAt(Math.Max(bore.WalkwayHeight, floor + 0.01f)) * side, edge = wall - side * bore.WalkwayWidth;
                Quad(bore, a, b, new Vector2(edge, bore.WalkwayHeight), new Vector2(wall, bore.WalkwayHeight), Vector2.UnitY, s_Walk, into);
                Quad(bore, a, b, new Vector2(edge, floor), new Vector2(edge, bore.WalkwayHeight), new Vector2(-side, 0f), s_Walk, into);
            }
        }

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

        static Vector4 WallColour(TunnelBore bore, float height, Vector2 inward)
        {
            if (bore.Use == TunnelUse.Canal) return s_Stone;
            Vector4 c;
            if (TunnelUses.IsRoad(bore.Use) || bore.Use == TunnelUse.FootCycle) c = height < 3.2f && Math.Abs(inward.X) > 0.5f ? s_Panel : inward.Y < -0.5f ? s_Roof : s_Wall;
            else c = s_Wall;
            c.W = -Math.Max(0f, bore.RingLength);
            return c;
        }

        static InsideVertex Vertex(TunnelBore bore, in Ring r, Vector2 p, Vector2 normal, Vector4 colour) => new InsideVertex
        {
            Position = r.At + r.Right * p.X + new Vector3(0f, p.Y, 0f),
            Normal = r.Right * normal.X + new Vector3(0f, normal.Y, 0f),
            Colour = colour,
            Light = new Vector4(Math.Min(r.Daylight, 1e5f), r.Along, bore.Lit && bore.LampSpacing > 0f ? 1f : 0f, Math.Max(1f, bore.LampSpacing)),
        };

        /// <summary>The strip between two cross-sections over the edge from p to q, seen from the side <paramref name="normal"/> points to.</summary>
        static void Quad(TunnelBore bore, in Ring a, in Ring b, Vector2 p, Vector2 q, Vector2 normal, Vector4 colour, List<InsideVertex> into)
        {
            InsideVertex ap = Vertex(bore, a, p, normal, colour), aq = Vertex(bore, a, q, normal, colour);
            InsideVertex bp = Vertex(bore, b, p, normal, colour), bq = Vertex(bore, b, q, normal, colour);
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
            List<Vector2> ring = bore.Outline.Ring(Arc);
            var middle = new Vector2(0f, (bore.Outline.Floor + bore.Outline.Roof) * 0.5f);
            var way = new Vector3(-r.Right.Z, 0f, r.Right.X) * inwards;
            for (int i = 0; i < ring.Count; i++)
            {
                InsideVertex a = Vertex(bore, r, middle, Vector2.Zero, s_Wall), b = Vertex(bore, r, ring[i], Vector2.Zero, s_Wall), c = Vertex(bore, r, ring[(i + 1) % ring.Count], Vector2.Zero, s_Wall);
                a.Normal = b.Normal = c.Normal = way;
                Facing(a, b, c, into);
            }
        }

        /// <summary>Half the length, half the width and the height of a lamp, metres.</summary>
        static readonly Vector3 s_LampSize = new Vector3(0.14f, 0.12f, 0.7f);

        /// <summary>The lamps: along the crown over a road or a path, high on the right-hand wall by a track. Spaced from the bore's start, so sections agree.</summary>
        static void Lamps(TunnelBore bore, float from, float to, List<InsideVertex> into)
        {
            if (!(bore.LampSpacing > 0.5f)) return;
            BoreOutline o = bore.Outline;
            bool crown = TunnelUses.IsRoad(bore.Use) || bore.Use == TunnelUse.FootCycle || bore.Use == TunnelUse.Canal;
            float y = crown ? o.Roof - 0.18f : Math.Min(o.SpringTop + o.RoofRise * 0.35f, 3.2f);
            float x = crown ? 0f : o.HalfWidthAt(y) - 0.2f;
            Vector4 colour = bore.Lit ? s_Lamp : s_LampOff;
            for (int k = (int)Math.Ceiling((from - bore.LampSpacing * 0.5f) / bore.LampSpacing); ; k++)
            {
                float d = (k + 0.5f) * bore.LampSpacing;
                if (d >= to) break;
                if (d < from) continue;
                Lamp(bore, d, x, y, colour, into);
                if (bore.HasDeckAt(d)) Lamp(bore, d, 0f, bore.DeckUnder - 0.05f, colour, into);
            }
        }

        static void Lamp(TunnelBore bore, float along, float x, float y, Vector4 colour, List<InsideVertex> into)
        {
            Ring a = RingAt(bore, along - s_LampSize.Z), b = RingAt(bore, along + s_LampSize.Z);
            Vector2 lo = new Vector2(x - s_LampSize.X, y - s_LampSize.Y), hi = new Vector2(x + s_LampSize.X, y);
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
            return new Ring { At = p, Right = new Vector3(way.Y, 0f, -way.X), Along = along, Daylight = TunnelBoreRegistry.ToDaylight(bore, along) };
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
                        HalfWidth = bore.Outline.HalfWidth + 0.1f, Floor = Math.Min(bore.FloorLevel, bore.Outline.Floor) - 0.3f, Roof = bore.Outline.Roof + 0.1f, Lit = bore.Lit && bore.LampSpacing > 0f,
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
                HalfWidth = bore.Outline.HalfWidth * TunnelEntrances.HoodWider + 0.1f, Floor = -0.6f, Roof = bore.Outline.Roof + bore.Outline.HalfWidth * (TunnelEntrances.HoodWider - 1f) + 0.1f,
            });
        }
    }
}
