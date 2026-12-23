using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// How the city import treats a street that passes over or under another of a different OSM level (issues #1205, #1206,
    /// <see cref="OsmStreetPass"/>): never joined to it, whatever the heights, and the ground under a deck dug until
    /// the road under it fits. Free of Unity. What a player draws is joined by its heights, as before.
    /// </summary>
    public static class ImportPasses
    {
        /// <summary>How far off the line of either street a place may be and still be their crossing, metres: the built curves stray up to a metre from OSM's line each.</summary>
        public const float OffLine = 2.5f;

        /// <summary>The farthest along the streets a place may be from their crossing, metres: two that cross at a glancing angle.</summary>
        public const float Most = 30f;

        /// <summary>The least the ground stands too high under a deck before it is dug, metres.</summary>
        public const float LeastDig = 0.05f;

        /// <summary>
        /// Whether a built road at <paramref name="p"/> running along <paramref name="direction"/> (either way) is the other street of
        /// one of a piece's crossings on two levels, and which (<paramref name="pass"/>): the place lies on both streets' lines there,
        /// and the road runs more along the other street than along the piece.
        /// </summary>
        public static bool Find(IReadOnlyList<OsmStreetPass> passes, Vector2 p, Vector2 direction, out OsmStreetPass pass)
        {
            pass = default;
            if (passes == null) return false;
            float best = float.MaxValue;
            for (int i = 0; i < passes.Count; i++)
            {
                OsmStreetPass c = passes[i];
                Vector2 off = p - c.At;
                float d = off.Length();
                if (d >= best || d > Most || Off(off, c.Other) > OffLine || Off(off, c.Along) > OffLine) continue;
                if (Math.Abs(Vector2.Dot(direction, c.Other)) <= Math.Abs(Vector2.Dot(direction, c.Along))) continue;
                best = d;
                pass = c;
            }

            return best < float.MaxValue;
        }

        /// <summary>How far from an end of the piece a place may be and still be that end, metres: the import's snap of ends, and the metre a built curve strays.</summary>
        public const float JoinedReach = 1.5f;

        /// <summary>The most a built road turns from the way a road OSM joins the piece to leaves it and is still that road, as a cosine (30 degrees).</summary>
        public const float JoinedCosine = 0.866f;

        /// <summary>
        /// Whether a built road at <paramref name="p"/> running along <paramref name="direction"/> (either way) is one OSM joins the
        /// piece to at an end of it (<see cref="OsmStreetPiece.Joins"/>, issue #1238): it stands at that end and leaves it as
        /// that road does.
        /// </summary>
        public static bool Joined(IReadOnlyList<OsmStreetJoin> joins, Vector2 p, Vector2 direction)
        {
            if (joins == null) return false;
            float length = direction.Length();
            if (length < 1e-6f) return false;
            direction /= length;
            for (int i = 0; i < joins.Count; i++)
            {
                OsmStreetJoin join = joins[i];
                if (Vector2.DistanceSquared(p, join.At) > JoinedReach * JoinedReach) continue;
                if (Math.Abs(Vector2.Dot(direction, join.Direction)) >= JoinedCosine) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a built road that ends at <paramref name="p"/>, running along <paramref name="direction"/> there, is the other
        /// street of one of a piece's crossings on two levels (<see cref="Find"/>) and not a road OSM joins the piece to there
        /// (<see cref="Joined"/>, issue #1238). Two streets that cross at a glancing angle run the same way for tens of
        /// metres, and so does the piece's own street past a bend: by its direction alone the next piece of a tunnel link was
        /// taken for the street over it, and the links of a square over a tunnel for the tunnel (Lisbon). For a node only: a
        /// road the piece's end lies on with no node there is told by <see cref="Find"/> alone, as OSM joins nothing there.
        /// </summary>
        public static bool PassedAtNode(IReadOnlyList<OsmStreetPass> passes, IReadOnlyList<OsmStreetJoin> joins, Vector2 p, Vector2 direction) =>
            !Joined(joins, p, direction) && Find(passes, p, direction, out _);

        /// <summary>How near a whole level down a sunk street is in a real tunnel, its roof carrying what is over it; less deep it lies in an open cutting.</summary>
        const float InTunnel = -0.95f, OnTheGround = -0.05f;

        /// <summary>What <see cref="OsmStreetPass.OtherSunk"/> is set to once the sunk street is built: in its tunnel there, or in an open cutting.</summary>
        public const float Tunnelled = -1f, Cutting = -0.5f;

        /// <summary>How far past the kerbs of a road in a cutting the ground beside it is the cutting's, metres.</summary>
        public const float CutMargin = 4f;

        /// <summary>Whether a piece passes over a sunk street where that street, coming up from its tunnel, lies in an open cutting: the piece needs a deck there.</summary>
        public static bool OverOpenCut(in OsmStreetPass pass) => pass.Over && pass.OtherSunk < OnTheGround && pass.OtherSunk > InTunnel;

        /// <summary>How far along a piece each way from the crossing the cutting under it reaches, metres.</summary>
        public static float CutReach(Vector2 along, Vector2 other, float otherHalfWidth) =>
            otherHalfWidth / Math.Max(0.3f, Math.Abs(along.X * other.Y - along.Y * other.X)) + CutMargin;

        /// <summary>A cutting under a road: how far along the road it lies, and how far each way its floor reaches.</summary>
        public readonly struct Cut
        {
            public readonly float At, Reach;

            public Cut(float at, float reach)
            {
                At = at;
                Reach = reach;
            }
        }

        /// <summary>The ground this little under the road's line is its bank: the deck ends there, metres.</summary>
        public const float Bank = 0.5f;

        /// <summary>The farthest past a cutting's floor its bank is looked for, metres.</summary>
        public const float MostBank = 24f;

        /// <summary>
        /// The stretches of a road that a deck carries over <paramref name="cuts"/>, in metres along it, in order: from bank to bank,
        /// the bank being where the <paramref name="ground"/> comes up to the road's <paramref name="line"/>. A stretch of less than
        /// <paramref name="least"/> between two decks, or between a deck and the road's end, is on the deck too. The points
        /// are <paramref name="step"/> metres apart.
        /// </summary>
        public static List<(float From, float To)> Decked(IReadOnlyList<float> ground, IReadOnlyList<float> line, float step, IReadOnlyList<Cut> cuts, float least)
        {
            int last = ground.Count - 1;
            float length = last * step;
            var spans = new List<(float From, float To)>();
            foreach (Cut cut in cuts)
            {
                int near = Math.Min(last, Math.Max(0, (int)Math.Round(cut.At / step)));
                int from = near, to = near;
                while (from > 0 && Under(from, cut)) from--;
                while (to < last && Under(to, cut)) to++;
                spans.Add((from * step, to * step));
            }

            spans.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To));
            var decks = new List<(float From, float To)>();
            foreach ((float from, float to) in spans)
            {
                float a = from < least ? 0f : from, b = length - to < least ? length : to;
                if (decks.Count > 0 && a - decks[decks.Count - 1].To < least) decks[decks.Count - 1] = (decks[decks.Count - 1].From, Math.Max(b, decks[decks.Count - 1].To));
                else decks.Add((a, b));
            }

            return decks;

            bool Under(int k, in Cut cut)
            {
                float off = Math.Abs(k * step - cut.At);
                return off <= cut.Reach || (off <= cut.Reach + MostBank && ground[k] < line[k] - Bank);
            }
        }

        static float Off(Vector2 v, Vector2 line) => Math.Abs(v.X * line.Y - v.Y * line.X);

        /// <summary>A deck over a road: how far along the road it crosses, how far each way it reaches, and the most the road may stand at under it.</summary>
        public readonly struct Deck
        {
            public readonly float At, Reach, Most;

            public Deck(float at, float reach, float most)
            {
                At = at;
                Reach = reach;
                Most = most;
            }
        }

        /// <summary>
        /// The ground along a road dug so that it passes under <paramref name="decks"/>: flat under each, and up from there at
        /// <paramref name="grade"/> until it meets the ground. Never raised. <paramref name="along"/> and
        /// <paramref name="ground"/>: how far along the road each point is, and the ground there. Null where nothing is to dig.
        /// </summary>
        public static float[] Dug(IReadOnlyList<float> along, IReadOnlyList<float> ground, IReadOnlyList<Deck> decks, float grade)
        {
            float[] dug = null;
            for (int k = 0; k < along.Count; k++)
            {
                float most = float.MaxValue;
                foreach (Deck deck in decks) most = Math.Min(most, deck.Most + grade * Math.Max(0f, Math.Abs(along[k] - deck.At) - deck.Reach));
                if (ground[k] <= most + LeastDig) continue;
                if (dug == null)
                {
                    dug = new float[ground.Count];
                    for (int i = 0; i < dug.Length; i++) dug[i] = ground[i];
                }

                dug[k] = most;
            }

            return dug;
        }
    }
}
