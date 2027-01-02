using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>A lane or track vehicles move on, across the road: its middle to the right of the centre line, its width, and which way it runs (-1, 0 for both, 1).</summary>
    public struct RunningWay
    {
        public float Offset, Width;
        public int Way;

        /// <summary>A sidewalk kept in a road's tunnel (#1744): the bore goes round it too, and it is the walkway of its side.</summary>
        public bool Walk;
    }

    /// <summary>One bore of a tunnel as it is drawn: where its middle is, its outline, its lining and a second deck.</summary>
    public struct DrawnBore
    {
        public float Offset;
        public BoreOutline Outline;
        public float Lining;
        public bool Service;
        public bool WalkwayLeft, WalkwayRight;
        public float DeckUnder, DeckTop;
    }

    /// <summary>
    /// The bores of a tunnel's section as they are drawn from inside and at the mouths (#1679), for every form: single and
    /// twin bores, a service bore, a cell of a shared box, two decks, a flat arch. Whatever runs in the tunnel stays on
    /// its own lanes and tracks, which do not spread apart as twin bores really do: so the drawn bores go round the
    /// lanes, never through them. The underground view shows the works at their true distance. Unity-free.
    /// </summary>
    public static class TunnelLayouts
    {
        /// <summary>Least room between a lane's or track's edge and the wall beside it.</summary>
        const float Edge = 0.25f;

        /// <summary>Room over the tallest vehicle let in on an upper deck, at the outer edge of its lanes.</summary>
        const float DeckHeadroom = 0.2f;

        /// <summary>The wall between two bores drawn close together: at least, and before the lanes get more room beside them than <see cref="Edge"/>.</summary>
        const float LeastWall = 0.3f, MostWall = 1f;

        public static List<DrawnBore> Of(in TunnelSection s, IReadOnlyList<RunningWay> ways)
        {
            var bores = new List<DrawnBore>();
            Span(ways, 0, out float left, out float right);
            BoreOutline own = BoreOutline.Of(s);
            float outer;
            if (s.Bores <= 1 || !Apart(ways, out float leftFrom, out float leftTo, out float rightFrom, out float rightTo))
            {
                DrawnBore one = Round(own, 0f, left, right);
                one.Lining = s.Lining;
                if (s.Decks > 1)
                {
                    one.DeckUnder = s.DeckRise - s.DeckSlab;
                    one.DeckTop = s.DeckRise;
                    // Near its mouths the upper carriageway climbs beside the lower one: the arch keeps clear of a vehicle in its corner.
                    one.Outline = ClearOf(one.Outline, Math.Max(one.Offset - left, right - one.Offset), s.DeckRise + s.HeightLimit + DeckHeadroom);
                }

                bores.Add(one);
                outer = one.Offset + one.Outline.HalfWidth + s.Lining;
            }
            else
            {
                float a = s.BoreOffset(0), b = s.BoreOffset(s.Bores - 1), half = own.HalfWidth - Edge;
                if (leftFrom >= a - half && leftTo <= a + half && rightFrom >= b - half && rightTo <= b + half)
                {
                    // The lanes lie in the true bores.
                    bores.Add(new DrawnBore { Offset = a, Outline = own, Lining = s.Lining, WalkwayLeft = true });
                    bores.Add(new DrawnBore { Offset = b, Outline = own, Lining = s.Lining, WalkwayRight = true });
                }
                else
                {
                    // A wide median stays solid ground between them, not two bores as wide as it.
                    float middle = (leftTo + rightFrom) * 0.5f, apart = rightFrom - leftTo;
                    float inner = Math.Max(Edge, Math.Min(Math.Min(Side(own, leftTo - leftFrom), Side(own, rightTo - rightFrom)), (apart - MostWall) * 0.5f));
                    float wall = Math.Max(LeastWall, apart - 2f * inner);
                    bores.Add(Between(own, leftFrom - Side(own, leftTo - leftFrom), middle - wall * 0.5f, s.Lining, true));
                    bores.Add(Between(own, middle + wall * 0.5f, rightTo + Side(own, rightTo - rightFrom), s.Lining, false));
                }

                DrawnBore last = bores[1];
                outer = last.Offset + last.Outline.HalfWidth + s.Lining;
            }

            if (s.HasService)
            {
                BoreOutline service = BoreOutline.Round(s.ServiceInner * 0.5f, s.ServiceCentreAbove);
                float lining = Math.Max(0.1f, (s.ServiceOuter - s.ServiceInner) * 0.5f), at = s.ServiceOffset;
                foreach (DrawnBore d in bores)
                {
                    // In its true place, unless a running bore is drawn there: then beside them all.
                    if (Math.Abs(at - d.Offset) < d.Outline.HalfWidth + s.Lining + s.ServiceOuter * 0.5f) at = float.NaN;
                }

                bores.Add(new DrawnBore { Offset = float.IsNaN(at) ? outer + 1f + s.ServiceOuter * 0.5f : at, Outline = service, Lining = lining, Service = true });
            }

            NoWalkwayOverSidewalks(bores, ways);
            return bores;
        }

        /// <summary>Width of the raised walkway drawn along a wall, metres.</summary>
        public const float Walkway = 0.7f;

        /// <summary>
        /// A sidewalk kept in the tunnel (#1744) is the walkway of its side: no raised walkway is drawn along the wall
        /// of a bore on the side it has a sidewalk.
        /// </summary>
        static void NoWalkwayOverSidewalks(List<DrawnBore> bores, IReadOnlyList<RunningWay> ways)
        {
            for (int i = 0; i < bores.Count; i++)
            {
                DrawnBore d = bores[i];
                if (d.Service || (!d.WalkwayLeft && !d.WalkwayRight)) continue;
                float from = d.Offset - d.Outline.HalfWidth, to = d.Offset + d.Outline.HalfWidth;
                foreach (RunningWay w in ways)
                {
                    float a = w.Offset - w.Width * 0.5f, b = w.Offset + w.Width * 0.5f;
                    if (!w.Walk || b <= from || a >= to) continue;
                    if (w.Offset < d.Offset) d.WalkwayLeft = false;
                    else d.WalkwayRight = false;
                }

                bores[i] = d;
            }
        }

        /// <summary>One bore round everything that runs in it, never narrower than the section has it.</summary>
        static DrawnBore Round(in BoreOutline own, float at, float left, float right)
        {
            float half = own.HalfWidth;
            if (right > left && (left - Edge < at - half || right + Edge > at + half))
            {
                float from = Math.Min(at - half, left - Edge), to = Math.Max(at + half, right + Edge);
                at = (from + to) * 0.5f;
                half = (to - from) * 0.5f;
            }

            // One made wider has upright walls: a circle drawn out sideways would take the room at the road's level.
            return new DrawnBore
            {
                Offset = at, Outline = half > own.HalfWidth ? new BoreOutline(half, own.Floor, own.Roof, Math.Min(own.RoofRise, half * 0.4f)) : own,
                WalkwayLeft = left - (at - half) > Walkway, WalkwayRight = at + half - right > Walkway,
            };
        }

        /// <summary>The outline with its arch flattened, and raised if need be, until it is <paramref name="height"/> high <paramref name="x"/> metres to the side.</summary>
        static BoreOutline ClearOf(in BoreOutline o, float x, float height)
        {
            x = Math.Min(x, o.HalfWidth);
            if (o.TopAt(x) >= height) return o;
            float roof = Math.Max(o.Roof, height), u = x / o.HalfWidth, drop = 1f - (float)Math.Sqrt(Math.Max(0f, 1f - u * u));
            return new BoreOutline(o.HalfWidth, o.Floor, roof, drop > 1e-4f ? Math.Min(o.RoofRise, (roof - height) / drop) : 0f, o.FloorSag);
        }

        /// <summary>Room beside the lanes on a bore's outer side, as the section has it.</summary>
        static float Side(in BoreOutline own, float lanes) => Math.Max(Edge, Math.Min(2f, own.HalfWidth - lanes * 0.5f));

        /// <summary>A bore between two walls: upright, under a low arch where the section's roof is round, so the corners of what runs in it stay clear.</summary>
        static DrawnBore Between(in BoreOutline own, float from, float to, float lining, bool first)
        {
            float half = Math.Max(0.5f, (to - from) * 0.5f);
            return new DrawnBore
            {
                Offset = (from + to) * 0.5f, Outline = new BoreOutline(half, own.Floor, own.Roof, Math.Min(own.RoofRise, half * 0.4f)),
                Lining = lining, WalkwayLeft = first, WalkwayRight = !first,
            };
        }

        static void Span(IReadOnlyList<RunningWay> ways, int way, out float from, out float to)
        {
            from = float.PositiveInfinity;
            to = float.NegativeInfinity;
            foreach (RunningWay w in ways)
            {
                if (way != 0 && w.Way != way) continue;
                from = Math.Min(from, w.Offset - w.Width * 0.5f);
                to = Math.Max(to, w.Offset + w.Width * 0.5f);
            }
        }

        /// <summary>The two directions' lanes side by side, left ones first. False when they are not kept apart.</summary>
        static bool Apart(IReadOnlyList<RunningWay> ways, out float leftFrom, out float leftTo, out float rightFrom, out float rightTo)
        {
            Span(ways, 1, out rightFrom, out rightTo);
            Span(ways, -1, out leftFrom, out leftTo);
            if (leftFrom > rightFrom) (leftFrom, leftTo, rightFrom, rightTo) = (rightFrom, rightTo, leftFrom, leftTo);
            bool both = rightTo > rightFrom && leftTo > leftFrom && leftTo <= rightFrom + 0.05f;
            foreach (RunningWay w in ways) both &= w.Way != 0;
            if (both) return true;

            // Tracks that run both ways: by the side of the centre line they lie on.
            leftFrom = rightFrom = float.PositiveInfinity;
            leftTo = rightTo = float.NegativeInfinity;
            foreach (RunningWay w in ways)
            {
                float from = w.Offset - w.Width * 0.5f, to = w.Offset + w.Width * 0.5f;
                if (w.Offset < 0f)
                {
                    leftFrom = Math.Min(leftFrom, from);
                    leftTo = Math.Max(leftTo, to);
                }
                else
                {
                    rightFrom = Math.Min(rightFrom, from);
                    rightTo = Math.Max(rightTo, to);
                }
            }

            return leftTo > leftFrom && rightTo > rightFrom && leftTo <= rightFrom + 0.05f;
        }
    }

    /// <summary>Bores that come out side by side, with one entrance (#1679): where it is, which way it goes in, and its model's site.</summary>
    public sealed class SharedEntrance
    {
        /// <summary>The middle of its plane at the running surface, and the level direction inwards.</summary>
        public Vector3 At;
        public Vector2 Inward;
        public readonly EntranceSite Site = new EntranceSite();

        /// <summary>The bore of each opening, and whether it is its end that comes out here.</summary>
        public readonly List<(TunnelBore bore, bool atEnd)> Mouths = new List<(TunnelBore bore, bool atEnd)>();

        /// <summary>The same number for the same entrance while its bores stay the same objects.</summary>
        public int Key;

        public Vector3 World(float x, float y, float z) => new Vector3(At.X + Inward.Y * x + Inward.X * z, At.Y + y, At.Z - Inward.X * x + Inward.Y * z);

        /// <summary>Gathers the open mouths of all bores into entrances: those of one tunnel, and others so near that their walls would meet.</summary>
        public static List<SharedEntrance> Of(IReadOnlyList<TunnelBore> bores)
        {
            var mouths = new List<Mouth>();
            foreach (TunnelBore b in bores)
            {
                if (b.Start.Open) mouths.Add(new Mouth(b, false));
                if (b.End.Open) mouths.Add(new Mouth(b, true));
            }

            // By place, so only neighbours are compared.
            var cells = new Dictionary<(int, int), List<int>>();
            (int, int) Cell(Vector3 p) => ((int)Math.Floor(p.X / Reach), (int)Math.Floor(p.Z / Reach));
            for (int i = 0; i < mouths.Count; i++)
            {
                (int, int) c = Cell(mouths[i].At);
                if (!cells.TryGetValue(c, out List<int> list)) cells.Add(c, list = new List<int>());
                list.Add(i);
            }

            var taken = new bool[mouths.Count];
            var entrances = new List<SharedEntrance>();
            for (int i = 0; i < mouths.Count; i++)
            {
                if (taken[i]) continue;
                taken[i] = true;
                var group = new List<Mouth> { mouths[i] };
                for (int k = 0; k < group.Count && group.Count < 6; k++)
                {
                    (int x, int z) = Cell(group[k].At);
                    for (int c = 0; c < 9; c++)
                    {
                        if (!cells.TryGetValue((x + c % 3 - 1, z + c / 3 - 1), out List<int> near)) continue;
                        foreach (int j in near)
                        {
                            if (taken[j] || group.Count >= 6 || !Together(group[k], mouths[j])) continue;
                            taken[j] = true;
                            group.Add(mouths[j]);
                        }
                    }
                }

                entrances.Add(From(group));
            }

            return entrances;
        }

        const float Reach = 60f;

        readonly struct Mouth
        {
            public readonly TunnelBore Bore;
            public readonly bool AtEnd;
            public readonly Vector3 At;
            public readonly Vector2 Inward;
            public TunnelMouth End => AtEnd ? Bore.End : Bore.Start;

            public Mouth(TunnelBore bore, bool atEnd)
            {
                Bore = bore;
                AtEnd = atEnd;
                At = bore.At(atEnd ? bore.Length : 0f, out Vector2 way);
                Inward = atEnd ? -way : way;
            }
        }

        static bool Together(in Mouth a, in Mouth b)
        {
            if (Vector2.Dot(a.Inward, b.Inward) < 0.97f || Math.Abs(a.At.Y - b.At.Y) > 3f) return false;
            float dx = b.At.X - a.At.X, dz = b.At.Z - a.At.Z;
            float along = Math.Abs(dx * a.Inward.X + dz * a.Inward.Y), across = Math.Abs(dx * a.Inward.Y - dz * a.Inward.X);
            float gap = across - a.Bore.Outline.HalfWidth - a.Bore.Lining - b.Bore.Outline.HalfWidth - b.Bore.Lining;
            bool own = a.Bore.Tunnel != 0 && a.Bore.Tunnel == b.Bore.Tunnel;
            // One bore over the other is no neighbour. A tunnel's own bores are drawn round its lanes with a thin wall
            // between them, thinner than two linings: they are side by side as long as their insides do not meet.
            if (own ? gap + a.Bore.Lining + b.Bore.Lining < -0.05f : gap < -1.5f) return false;
            return own ? along < 3f && gap < 40f : along < 6f && gap < 4f;
        }

        static SharedEntrance From(List<Mouth> group)
        {
            var e = new SharedEntrance();
            Vector2 inward = Vector2.Zero;
            foreach (Mouth m in group) inward += m.Inward;
            e.Inward = Vector2.Normalize(inward);
            Vector3 origin = group[0].At;
            float Along(Vector3 p) => (p.X - origin.X) * e.Inward.X + (p.Z - origin.Z) * e.Inward.Y;
            float Across(Vector3 p) => (p.X - origin.X) * e.Inward.Y - (p.Z - origin.Z) * e.Inward.X;
            float front = float.PositiveInfinity, left = float.PositiveInfinity, right = float.NegativeInfinity, low = float.PositiveInfinity;
            foreach (Mouth m in group)
            {
                front = Math.Min(front, Along(m.At));
                left = Math.Min(left, Across(m.At) - m.Bore.Outline.HalfWidth);
                right = Math.Max(right, Across(m.At) + m.Bore.Outline.HalfWidth);
                low = Math.Min(low, m.At.Y);
            }

            float middle = (left + right) * 0.5f;
            e.At = new Vector3(origin.X + e.Inward.X * front + e.Inward.Y * middle, low, origin.Z + e.Inward.Y * front - e.Inward.X * middle);
            group.Sort((a, b) => Across(a.At).CompareTo(Across(b.At)));
            var key = new HashCode();
            foreach (Mouth m in group)
            {
                TunnelMouth end = m.End;
                bool decked = m.Bore.HasDeckAt(m.AtEnd ? m.Bore.Length : 0f);
                if (e.Site.Kind == TunnelPortalKind.Auto) e.Site.Kind = end.Kind;
                e.Site.Hood = Math.Max(e.Site.Hood, end.Hood);
                e.Site.Straight |= end.Straight;
                e.Site.Sealed |= m.Bore.Use == TunnelUse.VacuumTube;
                e.Site.ClearHalf = Math.Max(e.Site.ClearHalf, Math.Abs(Across(m.At) - middle) + m.Bore.Outline.HalfWidth * 0.8f);
                e.Site.Openings.Add(new EntranceOpening
                {
                    X = Across(m.At) - middle, Y = m.At.Y - low, Outline = m.Bore.Outline, Lining = m.Bore.Lining, Set = Along(m.At) - front,
                    Floor = Math.Max(m.Bore.FloorLevel, m.Bore.Outline.Floor),
                    DeckUnder = decked ? m.Bore.DeckUnder : 0f, DeckTop = decked ? m.Bore.DeckTop : 0f,
                    Rise = RiseOf(m.Bore, m.AtEnd),
                });
                if (end.Building != TunnelPortalKind.Auto) (e.Site.Building, e.Site.BuildingHood) = (end.Building, Math.Max(e.Site.BuildingHood, end.BuildingHood));
                if (end.Approach != null && end.Approach.Length > 1 && e.Site.Approach.Count == 0)
                {
                    e.Site.ApproachHalf = end.ApproachHalf;
                    foreach (Vector3 p in end.Approach)
                    {
                        float dx = p.X - e.At.X, dz = p.Z - e.At.Z;
                        e.Site.Approach.Add(new Vector3(dx * e.Inward.Y - dz * e.Inward.X, p.Y - e.At.Y, dx * e.Inward.X + dz * e.Inward.Y));
                    }
                }

                e.Mouths.Add((m.Bore, m.AtEnd));
                key.Add(m.Bore);
                key.Add(m.AtEnd);
            }

            if (e.Site.Kind == TunnelPortalKind.Auto) e.Site.Kind = TunnelPortalKind.Headwall;
            e.Key = key.ToHashCode();
            return e;
        }

        /// <summary>
        /// The ground cut open at this entrance, as straight pieces that follow each bore from just before the plane to where the
        /// ground is well over its crown: start on the running surface, level direction, slope, length and the outline to cut.
        /// Then, as <see cref="HolePiece.Spare"/> pieces, <see cref="Beyond"/> further: nothing of the ground itself is in the bore there,
        /// but the coarse ground drawn while the fine is still being built lies lower beside a cutting (<c>TerrainLevelFloor</c>).
        /// </summary>
        public List<HolePiece> Holes()
        {
            List<HolePiece> pieces = new List<HolePiece>(), spare = new List<HolePiece>();
            List<EntranceCut> cuts = TunnelEntrances.Cuts(Site);
            for (int i = 0; i < cuts.Count; i++)
            {
                (TunnelBore bore, bool atEnd) = Mouths[i];
                float set = Site.Openings[i].Set, to = Math.Min(cuts[i].To - set, bore.Length);
                Vector3 mouth = bore.At(atEnd ? bore.Length : 0f, out Vector2 way);
                if (atEnd) way = -way;
                BoreOutline outline = cuts[i].Opening.Outline;
                float least = TunnelEntrances.CutFrom(bore.FloorLevel, bore.Outline);
                // Before the plane, level, along the bore's own direction.
                float before = -cuts[i].From + set;
                pieces.Add(new HolePiece { Start = new Vector3(mouth.X - way.X * before, mouth.Y, mouth.Z - way.Y * before), Way = way, Length = before + 0.05f, Outline = outline, Least = least });
                Vector3 from = mouth;
                float at = 0f;
                while (at < to - 0.01f)
                {
                    // As far as the bore stays straight.
                    float next = Math.Min(to, at + 4f);
                    while (next < to && Straight(bore, atEnd, at, Math.Min(to, next + 4f))) next = Math.Min(to, next + 4f);
                    Vector3 end = Inside(bore, atEnd, next);
                    float dx = end.X - from.X, dz = end.Z - from.Z, length = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (length > 0.01f)
                    {
                        pieces.Add(new HolePiece { Start = from, Way = new Vector2(dx / length, dz / length), Slope = (end.Y - from.Y) / length, Length = length + 0.05f, Outline = outline, Least = least });
                    }

                    from = end;
                    at = next;
                }

                for (float last = Math.Min(to + Beyond, bore.Length); at < last - 0.01f;)
                {
                    float next = Math.Min(last, at + 16f);
                    while (next < last && Straight(bore, atEnd, at, Math.Min(last, next + 16f))) next = Math.Min(last, next + 16f);
                    Vector3 end = Inside(bore, atEnd, next);
                    float dx = end.X - from.X, dz = end.Z - from.Z, length = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (length > 0.01f)
                    {
                        spare.Add(new HolePiece { Start = from, Way = new Vector2(dx / length, dz / length), Slope = (end.Y - from.Y) / length, Length = length + 0.05f, Outline = outline, Least = least, Spare = true });
                    }

                    from = end;
                    at = next;
                }
            }

            pieces.AddRange(spare);
            return pieces;
        }

        /// <summary>How much further a bore is cut out of the ground than the ground itself needs, metres: what ground drawn three levels too coarse on a map of 8 m cells lacks beside a cutting.</summary>
        public const float Beyond = 64f;

        /// <summary>How steeply a bore climbs over its first metres from a mouth, as far as an entrance's own lining goes on into the hill.</summary>
        static float RiseOf(TunnelBore bore, bool atEnd)
        {
            float over = Math.Min(12f, bore.Length);
            if (over < 1f) return 0f;
            float rise = (Inside(bore, atEnd, over).Y - Inside(bore, atEnd, 0f).Y) / over;
            return Math.Abs(rise) < 0.002f ? 0f : rise;
        }

        static Vector3 Inside(TunnelBore bore, bool atEnd, float metres) => bore.At(atEnd ? bore.Length - metres : metres, out _);

        static bool Straight(TunnelBore bore, bool atEnd, float from, float to)
        {
            Vector3 a = Inside(bore, atEnd, from), b = Inside(bore, atEnd, to);
            for (float d = from + 2f; d < to; d += 2f)
            {
                if (Vector3.Distance(Inside(bore, atEnd, d), Vector3.Lerp(a, b, (d - from) / (to - from))) > 0.08f) return false;
            }

            return true;
        }
    }

    /// <summary>A straight piece of bore cut out of the ground or of a wall (TunnelHoles.hlsl has the same test).</summary>
    public struct HolePiece
    {
        public Vector3 Start;
        public Vector2 Way;
        public float Slope, Length;
        public BoreOutline Outline;

        /// <summary>Nothing lower than this over the running surface is cut.</summary>
        public float Least;

        /// <summary>Needed only while the ground is drawn coarser than it is: left out first where there are too many.</summary>
        public bool Spare;

        public readonly bool Cuts(Vector3 p)
        {
            float dx = p.X - Start.X, dz = p.Z - Start.Z, along = dx * Way.X + dz * Way.Y;
            if (along < 0f || along > Length) return false;
            float up = p.Y - Start.Y - along * Slope;
            return up > Least && Outline.Contains(dx * Way.Y - dz * Way.X, up);
        }

        /// <summary>The openings other bores make in a room's walls: each from a little before to a little after where it goes through them.</summary>
        public static List<HolePiece> Into(TunnelBore room, IReadOnlyList<TunnelBore> bores)
        {
            var pieces = new List<HolePiece>();
            foreach (TunnelBore b in bores)
            {
                if (b.Room || b.Gaps == null) continue;
                // Only as far into the room as it takes to get through a slanting wall: the pillar or the other wall stays whole.
                float within = room.Closed ? 3.5f : room.Shapes != null ? 2.5f : 6f;
                foreach ((float from, float to) in b.Gaps)
                {
                    if (!TunnelBoreRegistry.RunsIn(room, b, from, to)) continue;
                    if (from > 0.1f) Add(pieces, b, from - 6f, from + within);
                    if (to < b.Length - 0.1f) Add(pieces, b, to - within, to + 6f);
                }
            }

            return pieces;
        }

        /// <summary>
        /// The pieces of a bore that pass under the edges of a square of drawn ground. The ground is drawn in squares, each
        /// with a strip hanging below its edges that hides the gaps to a coarser neighbour; under an edge that strip
        /// would stand across the bore. Each straight run of the bore's path that comes within its own half width of an
        /// edge is one piece, cut from just under the bore's floor up.
        /// </summary>
        public static void UnderEdges(TunnelBore b, float minX, float minZ, float maxX, float maxZ, List<HolePiece> into)
        {
            Vector3[] path = b.Path;
            if (path == null || path.Length < 2) return;
            float half = b.Outline.HalfWidth + 0.5f, least = Math.Max(b.FloorLevel, b.Outline.Floor) - 0.02f;
            var run = default(HolePiece);
            bool open = false;
            for (int k = 1; k < path.Length; k++)
            {
                Vector3 p = path[k - 1], q = path[k];
                float dx = q.X - p.X, dz = q.Z - p.Z, length = (float)Math.Sqrt(dx * dx + dz * dz);
                if (length < 0.01f) continue;
                float x0 = Math.Min(p.X, q.X) - half, x1 = Math.Max(p.X, q.X) + half, z0 = Math.Min(p.Z, q.Z) - half, z1 = Math.Max(p.Z, q.Z) + half;
                bool across = z0 <= maxZ && z1 >= minZ && ((x0 <= minX && x1 >= minX) || (x0 <= maxX && x1 >= maxX));
                across |= x0 <= maxX && x1 >= minX && ((z0 <= minZ && z1 >= minZ) || (z0 <= maxZ && z1 >= maxZ));
                if (!across)
                {
                    if (open) into.Add(run);
                    open = false;
                    continue;
                }

                if (open)
                {
                    // Straight on from the run so far: one piece.
                    float ex = q.X - run.Start.X, ez = q.Z - run.Start.Z, along = ex * run.Way.X + ez * run.Way.Y;
                    if (along > run.Length && Math.Abs(ex * run.Way.Y - ez * run.Way.X) < 0.1f && Math.Abs(q.Y - run.Start.Y - along * run.Slope) < 0.1f)
                    {
                        run.Length = along + 0.05f;
                        continue;
                    }

                    into.Add(run);
                }

                run = new HolePiece { Start = p, Way = new Vector2(dx / length, dz / length), Slope = (q.Y - p.Y) / length, Length = length + 0.05f, Outline = b.Outline, Least = least };
                open = true;
            }

            if (open) into.Add(run);
        }

        static void Add(List<HolePiece> pieces, TunnelBore b, float start, float stop)
        {
            Vector3 from = b.At(Math.Max(0f, start), out _), to = b.At(Math.Min(b.Length, stop), out _);
            float dx = to.X - from.X, dz = to.Z - from.Z, length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length < 0.1f) return;
            pieces.Add(new HolePiece { Start = from, Way = new Vector2(dx / length, dz / length), Slope = (to.Y - from.Y) / length, Length = length, Outline = b.Outline, Least = TunnelEntrances.CutFrom(b.FloorLevel, b.Outline) });
        }
    }
}
