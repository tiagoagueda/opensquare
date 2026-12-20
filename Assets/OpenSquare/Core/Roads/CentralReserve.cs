using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The central reserve between two close, parallel one-way carriageways of
    /// one road (#1253, #1206, #1207): the pairing of the carriageways, the strip of
    /// ground between their inner edges, and what stands on it (a barrier, or a
    /// rail along each edge with a graded verge between). Drawing only: it reads
    /// the roads, never changes the network. Plain maths, tested without Unity.
    ///
    /// <para>The strip is bounded by the road surfaces as drawn (<see cref="DrawnSurfaces"/>), not by the roads'
    /// nominal widths. From each point of a carriageway a line is cast square across it: the gap runs from where
    /// the surface it stands on ends to where the next surface begins, whatever draws either (a taper, a fork's
    /// auxiliary lane, a junction's plate). Only if that next surface is a carriageway the other way, of a road with a
    /// name in common, <see cref="MinGapMetres"/> to <see cref="MaxGapMetres"/> off, is there a reserve; so anything
    /// else lying in the gap (a slip road, a third carriageway, a crossing) ends it, square across.</para>
    ///
    /// <para>The pieces of a carriageway are strung together through their nodes first, so the reserve runs on
    /// through a plain join, a lane gained or dropped and a slip road on the outer side. <see cref="Book"/> does the work,
    /// and keeps it up to date edit by edit.</para>
    /// </summary>
    public static partial class CentralReserve
    {
        /// <summary>The widest gap between two carriageways' edges that still has a reserve, metres.</summary>
        public const float MaxGapMetres = 15f;

        /// <summary>The widest gap that still has a reserve where either is a slip road: two ramps side by side get a barrier, a loop and the ramp round it keep their grass, metres.</summary>
        public const float MaxLinkGapMetres = 4f;

        /// <summary>The narrowest gap: closer than this the carriageways touch or overlap, and there is nothing to draw between them.</summary>
        public const float MinGapMetres = 0.4f;

        /// <summary>The shortest stretch worth a reserve, metres.</summary>
        public const float MinLengthMetres = 12f;

        /// <summary>The carriageways' directions may differ from exactly opposite by this many degrees.</summary>
        public const float MaxAngleDegrees = 20f;

        /// <summary>The strip stays this far inside each drawn road edge, metres.</summary>
        public const float EdgeMargin = 0.1f;

        /// <summary>The two edges, and anything else at road level between them, lie within this height of each other, metres; a road further above or below passes over or under.</summary>
        public const float LevelMetres = 4.5f;

        /// <summary>A stretch shorter than <see cref="MinMakeMetres"/> whose edges come nowhere this near each other in height has no reserve, metres: where one carriageway climbs away from the other, loose pieces stood beside the wall between them.</summary>
        public const float ShortLevelMetres = 3f;

        /// <summary>Two pieces of one carriageway go on from each other at a node within this many degrees of straight on.</summary>
        public const float MaxBendDegrees = 35f;

        /// <summary>A cross-section is taken at least every this many metres along a carriageway.</summary>
        const float StationMetres = 2.5f;

        /// <summary>Where an edge moves or the reserve ends between two cross-sections, the place is found this closely, metres.</summary>
        const float FinestMetres = 0.1f;

        /// <summary>An edge between two cross-sections may lie this far off the straight line between them, metres (less than <see cref="EdgeMargin"/>).</summary>
        const float Straightness = 0.05f;

        /// <summary>Surfaces closer to each other than this are one surface: a hairline between two pieces is no gap, metres.</summary>
        const float Hairline = 0.25f;

        /// <summary>How far beyond its own half width a carriageway's drawn surface may reach (pushed aside at a fork, an auxiliary lane), metres.</summary>
        const float Reach = 9f;

        /// <summary>A hole in a carriageway's own surface (at a node) up to this long does not end the reserve, metres.</summary>
        const float HoleMetres = 8f;

        /// <summary>One piece of a one-way carriageway, node to node, as the reserve sees it.</summary>
        public sealed class Carriageway
        {
            /// <summary>Unique, not negative; carriageways are dealt with in this order. Its surface's owner in <see cref="DrawnSurfaces"/>.</summary>
            public long Id;

            /// <summary>The street's name; empty for none.</summary>
            public string Name = string.Empty;

            /// <summary>The nodes its traffic comes from and goes to (not negative); -1 for none.</summary>
            public long FromNode = -1, ToNode = -1;

            /// <summary>A slip road.</summary>
            public bool Link;

            /// <summary>Half the width of the whole carriageway, centre line to outer edge, metres.</summary>
            public float HalfWidth;

            /// <summary>The centre line in the direction of travel, node to node, x east, y up, z north; a vertex about every 5 m or less.</summary>
            public Vector3[] Line = Array.Empty<Vector3>();

            /// <summary>Per vertex: the road is carried on a bridge or viaduct there (null for none).</summary>
            public bool[] Deck;

            /// <summary>Per vertex: nothing is drawn here (the road runs in a tunnel; null for none).</summary>
            public bool[] Hidden;
        }

        /// <summary>The owner of a node's surface (its plate, joint or fork piece) in <see cref="DrawnSurfaces"/>.</summary>
        public static long NodeOwner(long node) => ~node;

        /// <summary>One cross-section of a reserve: the two edges it runs between, at the roads' heights.</summary>
        public struct Sample
        {
            /// <summary><see cref="EdgeMargin"/> off the first carriageway's inner edge.</summary>
            public Vector3 Left;

            /// <summary><see cref="EdgeMargin"/> off the second carriageway's inner edge, straight across from <see cref="Left"/>.</summary>
            public Vector3 Right;

            /// <summary>Both carriageways are on a structure here: the strip is a deck, not ground.</summary>
            public bool Deck;

            /// <summary>The strip's width, metres.</summary>
            public readonly float Gap => Vector2.Distance(new Vector2(Left.X, Left.Z), new Vector2(Right.X, Right.Z));
        }

        /// <summary>One unbroken stretch of reserve between two carriageways, of one make all along.</summary>
        public sealed class Section
        {
            /// <summary>The carriageways it lies between, each by the lowest id of its pieces (<see cref="Sample.Left"/> is on the first).</summary>
            public long First, Second;

            public readonly List<Sample> Samples = new List<Sample>();

            /// <summary>Its length along the first carriageway, metres.</summary>
            public float Length;

            /// <summary>On a structure throughout.</summary>
            public bool Deck;

            /// <summary>Made as a wide one (a rail along each edge), else a narrow one (a single barrier): <see cref="ProfileFor(float, bool, bool)"/>.</summary>
            public bool Wide;
        }

        /// <summary>The reserves between carriageways drawn as plain ribbons of their own widths.</summary>
        public static List<Section> Find(IReadOnlyList<Carriageway> roads)
        {
            var drawn = new DrawnSurfaces();
            if (roads != null)
            {
                foreach (Carriageway r in roads)
                {
                    if (r?.Line != null && r.Line.Length >= 2 && r.HalfWidth > 0f) drawn.AddRibbon(r.Id, r.Line, r.HalfWidth);
                }
            }

            return Find(roads, drawn);
        }

        /// <summary>
        /// Every stretch of reserve between the given carriageways, bounded by every road and junction surface
        /// <paramref name="drawn"/> (those of other roads too), in a fixed order (by the first carriageway's lowest id,
        /// then along it). Each pair is looked at from the one with the lower id.
        /// </summary>
        public static List<Section> Find(IReadOnlyList<Carriageway> roads, DrawnSurfaces drawn)
        {
            if (roads == null || drawn == null) return new List<Section>();
            var book = new Book(drawn);
            foreach (Carriageway r in roads)
            {
                if (r != null) book.SetRoad(r);
            }

            book.Work();
            return book.Sections();
        }

        static Vector2 Flat(Vector3 p) => new Vector2(p.X, p.Z);

        static Vector2 Heading(Vector3[] line, int i)
        {
            Vector2 d = Flat(line[i + 1] - line[i]);
            float length = d.Length();
            return length > 1e-4f ? d / length : Vector2.Zero;
        }

        static float Length(List<Sample> run, int from, int to)
        {
            float length = 0f;
            for (int k = from + 1; k <= to; k++) length += Vector2.Distance(Flat(run[k - 1].Left), Flat(run[k].Left));
            return length;
        }

        /// <summary>A wide reserve becomes a narrow one only this much under the limit, metres: so it does not change back and forth.</summary>
        const float Settle = 1f;

        /// <summary>A stretch made otherwise than its neighbours is at least this long, metres.</summary>
        const float MinMakeMetres = 40f;

        /// <summary>Whether an unbroken stretch is worth a reserve: long enough, and not a loose piece between carriageways at unlike heights.</summary>
        static bool Worth(List<Sample> run)
        {
            if (run.Count < 2) return false;
            float length = Length(run, 0, run.Count - 1);
            if (length >= MinMakeMetres || length < MinLengthMetres) return length >= MinLengthMetres;
            foreach (Sample s in run)
            {
                if (Math.Abs(s.Left.Y - s.Right.Y) <= ShortLevelMetres) return true;
            }

            return false;
        }

        /// <summary>Cuts an unbroken stretch where it goes onto or off a structure, and where it changes between narrow and wide for good.</summary>
        static void Split(long first, long second, List<Sample> run, List<Section> into)
        {
            for (int from = 0; from < run.Count - 1;)
            {
                // Between two samples it is a deck where both are.
                bool deck = run[from].Deck && run[from + 1].Deck;
                int to = from + 1;
                while (to + 1 < run.Count && (run[to].Deck && run[to + 1].Deck) == deck) to++;
                SplitMake(first, second, run, from, to, deck, into);
                from = to;
            }
        }

        static void SplitMake(long first, long second, List<Sample> run, int from, int to, bool deck, List<Section> into)
        {
            float limit = deck ? DeckSingleUpTo : PavedUpTo;
            var parts = new List<(int From, int To, bool Wide)>();
            bool wide = run[from].Gap > limit;
            int start = from;
            for (int k = from + 1; k <= to; k++)
            {
                bool now = run[k].Gap > (wide ? limit - Settle : limit);
                if (now == wide) continue;
                parts.Add((start, k, wide));
                start = k;
                wide = now;
            }

            if (start < to) parts.Add((start, to, wide));
            // The shortest stretch takes its neighbours' make, until each is long enough to be seen as one.
            while (parts.Count > 1)
            {
                int shortest = 0;
                float least = float.MaxValue;
                for (int k = 0; k < parts.Count; k++)
                {
                    float length = Length(run, parts[k].From, parts[k].To);
                    if (length >= least) continue;
                    least = length;
                    shortest = k;
                }

                if (least >= MinMakeMetres) break;
                int a = Math.Max(0, shortest - 1), b = Math.Min(parts.Count - 1, shortest + 1);
                (int, int, bool) joined = (parts[a].From, parts[b].To, !parts[shortest].Wide);
                parts.RemoveRange(a, b - a + 1);
                parts.Insert(a, joined);
            }

            foreach ((int f, int t, bool w) in parts)
            {
                var section = new Section { First = first, Second = second, Deck = deck, Wide = w, Length = Length(run, f, t) };
                for (int k = f; k <= t; k++)
                {
                    Sample s = run[k];
                    s.Deck = deck;
                    section.Samples.Add(s);
                }

                into.Add(section);
            }
        }

        /// <summary>What a reserve is made of.</summary>
        public enum Surface : byte
        {
            /// <summary>Paved or a deck: flat between the edges.</summary>
            Paved,

            /// <summary>Grass, a little lower in the middle, graded from one edge's height to the other's.</summary>
            Verge,
        }

        /// <summary>What stands on a reserve of one width: surface, barriers and their sizes, in metres from the first edge.</summary>
        public struct Profile
        {
            public Surface Surface;

            /// <summary>How many barriers (0 to 2) and where each one's middle is, across from the first edge.</summary>
            public int Barriers;
            public float Barrier0, Barrier1;

            /// <summary>Width and height of one barrier.</summary>
            public float BarrierWidth, BarrierHeight;

            /// <summary>How far the middle of the surface lies below the line between the edges (a verge only).</summary>
            public float Dip;
        }

        /// <summary>A solid concrete barrier's width and height, metres.</summary>
        public const float ConcreteWidth = 0.6f, ConcreteHeight = 0.8f;

        /// <summary>A guardrail's width and height, and how far it stands inside each edge, metres.</summary>
        public const float RailWidth = 0.18f, RailHeight = 0.75f, RailInset = 0.7f;

        /// <summary>Widest gap one concrete barrier closes with paving either side, metres.</summary>
        public const float PavedUpTo = 4f;

        /// <summary>The widest a deck's reserve is a single barrier, metres; wider has a rail along each edge.</summary>
        public const float DeckSingleUpTo = 8f;

        /// <summary>What a reserve of this width is made of: narrow, one concrete barrier on paving (or filling a very narrow gap); wide, a graded verge with a rail along each edge. A deck is always paved.</summary>
        public static Profile ProfileFor(float gap, bool deck) => ProfileFor(gap, deck, gap > (deck ? DeckSingleUpTo : PavedUpTo));

        /// <summary>As <see cref="ProfileFor(float, bool)"/> for one width of a section made as a wide one or a narrow one throughout (<see cref="Section.Wide"/>).</summary>
        public static Profile ProfileFor(float gap, bool deck, bool wide)
        {
            var p = new Profile { BarrierHeight = ConcreteHeight };
            if (!wide)
            {
                p.Surface = Surface.Paved;
                p.Barriers = 1;
                p.BarrierWidth = Math.Min(ConcreteWidth, gap);
                p.Barrier0 = gap * 0.5f;
                return p;
            }

            p.Surface = deck ? Surface.Paved : Surface.Verge;
            p.Dip = deck ? 0f : Math.Min(0.3f, gap * 0.03f);
            p.Barriers = 2;
            p.BarrierWidth = Math.Min(RailWidth, gap * 0.25f);
            p.BarrierHeight = RailHeight;
            // Where it narrows the rails come together, each still on its own side.
            p.Barrier0 = Math.Min(RailInset, gap * 0.25f);
            p.Barrier1 = gap - p.Barrier0;
            return p;
        }

        /// <summary>The surface over the ground is laid in this many pieces across, the same all along a section, so its slices join point to point.</summary>
        public const int CrossPieces = 6;

        /// <summary>How far the strip lies above the ground where the ground stands higher than the line between the edges, metres.</summary>
        public const float GroundLift = 0.12f;

        /// <summary>
        /// The surface across one sample: points from the first edge to the second as (across, height),
        /// the heights running straight from one edge's to the other's, with a verge's dip in the middle.
        /// </summary>
        public static (float Across, float Y)[] Cross(in Sample s, in Profile profile)
        {
            float gap = s.Gap;
            float y0 = s.Left.Y, y1 = s.Right.Y;
            if (profile.Dip <= 0f) return new[] { (0f, y0), (gap, y1) };
            return new[] { (0f, y0), (gap * 0.5f, (y0 + y1) * 0.5f - profile.Dip), (gap, y1) };
        }

        /// <summary>
        /// As <see cref="Cross(in Sample, in Profile)"/> in <see cref="CrossPieces"/> pieces, over the
        /// <paramref name="ground"/> (its height at x and z): where that stands higher than the line between the edges
        /// the strip lies on it, so the ground never shows through in patches.
        /// </summary>
        public static (float Across, float Y)[] Cross(in Sample s, in Profile profile, Func<float, float, float> ground)
        {
            if (ground == null) return Cross(s, profile);
            float gap = s.Gap;
            var points = new (float Across, float Y)[CrossPieces + 1];
            for (int k = 0; k <= CrossPieces; k++)
            {
                float f = k / (float)CrossPieces;
                float y = s.Left.Y + (s.Right.Y - s.Left.Y) * f - profile.Dip * (1f - Math.Abs(2f * f - 1f));
                Vector3 p = PointAt(s, gap * f, 0f);
                points[k] = (gap * f, Math.Max(y, ground(p.X, p.Z) + GroundLift));
            }

            return points;
        }

        /// <summary>The height of a surface (<see cref="Cross(in Sample, in Profile)"/>) <paramref name="across"/> metres from its first edge.</summary>
        public static float HeightAt((float Across, float Y)[] cross, float across)
        {
            for (int k = 1; k < cross.Length; k++)
            {
                if (across > cross[k].Across && k + 1 < cross.Length) continue;
                float span = cross[k].Across - cross[k - 1].Across;
                float f = span > 1e-5f ? Math.Max(0f, Math.Min(1f, (across - cross[k - 1].Across) / span)) : 0f;
                return cross[k - 1].Y + (cross[k].Y - cross[k - 1].Y) * f;
            }

            return cross[0].Y;
        }

        /// <summary>The point <paramref name="across"/> metres from the first edge along a sample, on the ground plane, with the height of <paramref name="y"/>.</summary>
        public static Vector3 PointAt(in Sample s, float across, float y)
        {
            float gap = s.Gap;
            float f = gap > 1e-4f ? across / gap : 0f;
            return new Vector3(s.Left.X + (s.Right.X - s.Left.X) * f, y, s.Left.Z + (s.Right.Z - s.Left.Z) * f);
        }
    }
}
