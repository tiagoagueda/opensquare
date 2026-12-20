using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Streets OSM draws side by side closer than the game builds them (issue #1115): a service road
    /// 3 m from an avenue it runs along, a footpath beside a railway, two local streets touching for
    /// 300 m along a hillside. OSM draws each street's middle line; the game builds each street with
    /// its lanes and pavements around that line, so two lines a few metres apart give two surfaces
    /// lying over each other, kerb over kerb. The lesser street is moved aside, square to the greater,
    /// until their edges are <see cref="ApartGap"/> apart.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The gap left between the edges of two streets side by side, metres.</summary>
        public const float ApartGap = 0.5f;

        /// <summary>The most a street is moved aside, metres: one deeper inside another is left where OSM drew it.</summary>
        public const float ApartMost = 10f;

        /// <summary>
        /// Streets of this <see cref="MergeRank"/> and below are moved off any street that outranks them (trunk
        /// roads and lesser streets); a motorway only off another motorway's carriageway beside it (issue #1201:
        /// the two are no longer merged into one street, <see cref="KeptAsCarriageways"/>). Railways are never
        /// moved, nor slip roads: where one leaves its road it is a fork, drawn as one.
        /// </summary>
        const int ApartFromRank = 1;

        /// <summary>Cosine of the most two streets may turn from each other and still run side by side (20°).</summary>
        const float ApartCosine = 0.94f;

        /// <summary>Points of streets moved aside off a street beside them (issue #1115).</summary>
        public int PushedApart;

        /// <summary>
        /// Moves each street's points off the streets and railways beside it that outrank it
        /// (<see cref="Outranks"/>): a point whose street runs along the other (within 20°) closer than
        /// their two half-widths and <see cref="ApartGap"/> moves square to the other until their edges
        /// are that far apart, by at most <see cref="ApartMost"/>, never onto a railway on the far side,
        /// and eased in and out along the street (<see cref="ApartSlope"/>). A long straight stretch gets
        /// points every <see cref="ApartStep"/> where it moves. A motorway moves only off another motorway
        /// (<see cref="ApartFromRank"/>), and off the ground only motorway and trunk carriageways move, off
        /// those on the same level, bridge or tunnel as them (issue #1201: two carriageways side by side on
        /// twin viaducts), and never towards the opposite carriageway (#1250: pushed off a slip road that
        /// joins beside it, it lay over the other one, and the two were built as one junction). Left alone: slip roads and railways, other streets off the ground, points two
        /// streets share and those within
        /// twice that distance of one (a fork, drawn as one by the road meshes), points closer than
        /// <see cref="TwinReach"/> (one street drawn twice, merged later as twins), level crossings, and
        /// a point pushed opposite ways by streets on both sides. Every move is found from the lines as
        /// OSM drew them and made at the end, in the order of the ways, so the result depends only on the
        /// data.
        /// Streets are measured where they will be laid (<see cref="PlaceLines"/>), not on OSM's lines: the two carriageways of
        /// Lisbon's 2a Circular, drawn 12 m apart but 20 m apart by their <c>placement</c>, were pushed 6 m further, over a slip road (#1238).
        /// It runs before <see cref="FollowMovedJunctions"/>, so a slip road follows a gore it pushed as it follows
        /// one the merge moved, rather than kinking where it leaves (issue #1247).
        /// </summary>
        void KeepApart(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            var lines = new List<(Way Way, Vector2[] Line, float Half, int Rank)>();
            var grid = new RoadSpatialGrid(SearchCell);
            var railNodes = new HashSet<long>();
            var junctions = new HashSet<long>();
            var seen = new HashSet<long>();
            foreach (Way way in ways)
            {
                if (way.Nodes == null) continue;
                foreach (long n in way.Nodes)
                {
                    if (!seen.Add(n)) junctions.Add(n);   // a way through a node twice counts as a junction: harmless
                }
            }

            float widest = 0f;
            var boxes = new List<(Vector2 Min, Vector2 Max)>();
            var nodeSets = new Dictionary<int, HashSet<long>>();
            HashSet<long> NodesOf(int j)
            {
                if (!nodeSets.TryGetValue(j, out HashSet<long> set)) nodeSets[j] = set = new HashSet<long>(lines[j].Way.Nodes);
                return set;
            }

            foreach (Way way in ways)
            {
                OsmStreetProfile p = way.Profile;
                if (p == null || way.Nodes.Count < 2 || !AllPlaced(way, positions)) continue;
                if (p.Rail != null)
                {
                    foreach (long n in way.Nodes) railNodes.Add(n);
                }

                // Off the ground only the carriageways of motorways and trunk roads (issue #1201), kept apart from those on the same deck.
                bool ground = p.Level == 0 && !p.Bridge && !p.Tunnel;
                if (!ground && (p.Rail != null || !KeptAsCarriageways(p.Class) || IsLink(p))) continue;
                float half = (p.Rail != null ? p.Rail.TotalWidth : p.TotalWidth) * 0.5f;
                if (half <= 0f) continue;
                Vector2[] line = AsLaid(Points(way, positions).ToArray(), p.PlacementOffset);
                Box(line, out Vector2 min, out Vector2 max);
                if ((max.X - min.X) * (max.Y - min.Y) > 4096f * 200f * 200f) continue;   // kilometres across: left alone
                grid.Add(lines.Count, min.X, min.Y, max.X, max.Y);
                lines.Add((way, line, half, MergeRank(p)));
                boxes.Add((min, max));
                widest = Math.Max(widest, half);
            }

            var pushes = new Dictionary<long, Vector2>();
            var order = new List<long>();
            var blocked = new HashSet<long>();
            var inserts = new List<(Way Way, int After, long Id, Vector2 At)>();
            var nearby = new List<int>();
            var majors = new List<int>();
            var facing = new List<int>();   // carriageways that run the other way beside a carriageway
            var near = new Dictionary<int, (int From, int To)>();   // the pieces of each that come near enough
            for (int i = 0; i < lines.Count; i++)
            {
                (Way minor, Vector2[] line, float half, int rank) = lines[i];
                List<Vector2> drawn = Points(minor, positions);   // what moves: OSM's line, by as much as the laid one must
                if (minor.Profile.Rail != null || IsLink(minor.Profile)) continue;
                bool motorway = rank < ApartFromRank;   // moved only off another motorway (issue #1201)
                bool carriageway = OneWay(minor.Profile, out bool onward);
                float reach = half + widest + ApartGap + (carriageway ? ApartMost : 0f);
                Box(line, out Vector2 min, out Vector2 max);
                grid.Query(min.X - reach, min.Y - reach, max.X + reach, max.Y + reach, nearby);
                nearby.Sort();

                // The streets and railways that outrank it near enough to touch it: most streets have none.
                majors.Clear();
                facing.Clear();
                near.Clear();
                foreach (int j in nearby)
                {
                    if (j == i) continue;
                    (Way major, Vector2[] _, float otherHalf, int otherRank) = lines[j];
                    if (major.Id == minor.Id || !SameDeck(major.Profile, minor.Profile)) continue;
                    bool outranks = !(motorway && (major.Profile.Rail != null || otherRank != rank || IsLink(major.Profile))) &&
                        Outranks(otherRank, otherHalf, major, rank, half, minor);
                    bool beside = carriageway && OneWay(major.Profile, out _);
                    if (!outranks && !beside) continue;
                    // The opposite carriageway is clear of this one now: looked for as far off as this one may be pushed.
                    float grow = half + otherHalf + ApartGap + (beside ? ApartMost : 0f);
                    (Vector2 bmin, Vector2 bmax) = boxes[j];
                    if (bmin.X - grow > max.X || bmax.X + grow < min.X || bmin.Y - grow > max.Y || bmax.Y + grow < min.Y) continue;
                    // Only its pieces near this street's box are searched: a long avenue has hundreds.
                    Vector2[] otherLine = lines[j].Line;
                    int from = -1, to = -1;
                    for (int k = 1; k < otherLine.Length; k++)
                    {
                        Vector2 a = otherLine[k - 1], b = otherLine[k];
                        if (Math.Min(a.X, b.X) - grow > max.X || Math.Max(a.X, b.X) + grow < min.X || Math.Min(a.Y, b.Y) - grow > max.Y || Math.Max(a.Y, b.Y) + grow < min.Y) continue;
                        if (from < 0) from = k;
                        to = k;
                    }

                    if (from < 0) continue;
                    if (outranks) majors.Add(j);
                    if (beside) facing.Add(j);
                    near[j] = (from, to);
                }

                if (majors.Count == 0) continue;

                // Where it shares a node with each of them (forks), found once.
                var shared = new Dictionary<int, List<Vector2>>();
                bool NearFork(int j, Vector2 p, float within)
                {
                    if (!shared.TryGetValue(j, out List<Vector2> at))
                    {
                        shared[j] = at = new List<Vector2>();
                        HashSet<long> other = NodesOf(j);
                        foreach (long n in minor.Nodes)
                        {
                            if (other.Contains(n) && positions.TryGetValue(n, out Vector2 q)) at.Add(q);
                        }
                    }

                    foreach (Vector2 q in at)
                    {
                        if (Vector2.DistanceSquared(q, p) < within * within) return true;
                    }

                    return false;
                }

                // How far a point of this street at p, running along, moves off the streets beside it; false when
                // streets on both sides push it opposite ways.
                bool Push(Vector2 p, Vector2 along, long node, out Vector2 push)
                {
                    push = Vector2.Zero;
                    foreach (int j in majors)
                    {
                        (Way _, Vector2[] other, float otherHalf, int _) = lines[j];
                        float need = half + otherHalf + ApartGap;
                        (Vector2 bmin, Vector2 bmax) = boxes[j];
                        if (p.X < bmin.X - need || p.X > bmax.X + need || p.Y < bmin.Y - need || p.Y > bmax.Y + need) continue;
                        if (node != 0 && NodesOf(j).Contains(node)) continue;
                        Vector2 q = NearestOnLine(p, other, near[j], out Vector2 direction);
                        float d = Vector2.Distance(p, q);
                        if (d > 1e-3f && Math.Abs(Vector2.Dot((p - q) / d, direction)) > 0.5f) continue;   // past its end, not beside it

                        // A junction abreast of the other's end is where the two meet other streets, not beside each other.
                        if (node != 0 && junctions.Contains(node) &&
                            (Vector2.DistanceSquared(q, other[0]) < 1e-4f || Vector2.DistanceSquared(q, other[other.Length - 1]) < 1e-4f)) continue;
                        if (d >= need || d < TwinReach || need - d > ApartMost) continue;
                        if (Math.Abs(Vector2.Dot(along, direction)) < ApartCosine) continue;
                        if (NearFork(j, p, 2f * need)) continue;
                        Vector2 off = (p - q) / d * (need - d);
                        if (push != Vector2.Zero && Vector2.Dot(push, off) < 0f) return false;   // between two: left alone
                        if (off.LengthSquared() > push.LengthSquared()) push = off;
                    }

                    if (push == Vector2.Zero) return true;

                    // Never onto a railway on the far side: only as far as there is room, halved until it fits. (Kept off
                    // the streets on the far side as well, a street squeezed between two was left lying over both.)
                    bool Room(Vector2 to)
                    {
                        foreach (int j in majors)
                        {
                            (Way other, Vector2[] otherLine, float otherHalf, int _) = lines[j];
                            if (other.Profile.Rail == null || (node != 0 && NodesOf(j).Contains(node))) continue;
                            float need = half + otherHalf + ApartGap;
                            float now = Vector2.Distance(p, NearestOnLine(p, otherLine, near[j], out _));
                            float then = Vector2.Distance(to, NearestOnLine(to, otherLine, near[j], out _));
                            if (then < need - 0.01f && then < now && !NearFork(j, p, 2f * need)) return false;
                        }

                        // Nor onto the opposite carriageway: the slip road it is pushed off goes its own way, and is drawn beside it.
                        foreach (int j in facing)
                        {
                            (Way other, Vector2[] otherLine, float otherHalf, int _) = lines[j];
                            float need = half + otherHalf + ApartGap, now = Vector2.Distance(p, NearestOnLine(p, otherLine, near[j], out Vector2 direction));
                            if (now > need + ApartMost || !OneWay(other.Profile, out bool otherOnward)) continue;
                            if (Vector2.Dot(along, direction) * (onward == otherOnward ? 1f : -1f) > -ApartCosine) continue;
                            float then = Vector2.Distance(to, NearestOnLine(to, otherLine, near[j], out _));
                            if (then < need - 0.01f && then < now) return false;
                        }

                        return true;
                    }

                    for (int halving = 0; halving < 4 && !Room(p + push); halving++) push *= 0.5f;
                    if (!Room(p + push)) push = Vector2.Zero;

                    return true;
                }

                // Its points in order along it, with the points added every ApartStep along a long straight stretch
                // (it has no points of its own there to move): node, or 0 for an added point after node index k.
                var run = new List<(long Node, int After, Vector2 At, float Along, Vector2 Push, bool Stuck)>();
                float walked = 0f;
                for (int k = 0; k < line.Length; k++)
                {
                    if (k > 0)
                    {
                        Vector2 a = line[k - 1], b = line[k];
                        float length = Vector2.Distance(a, b);
                        int steps = (int)(length / ApartStep);
                        Vector2 dir = length > 1e-3f ? (b - a) / length : Vector2.UnitX;
                        for (int s = 1; s < steps; s++)
                        {
                            Vector2 at = Vector2.Lerp(a, b, s / (float)steps);
                            bool ok = Push(at, dir, 0, out Vector2 push);
                            run.Add((0, k - 1, Vector2.Lerp(drawn[k - 1], drawn[k], s / (float)steps), walked + length * s / steps, ok ? push : Vector2.Zero, !ok));
                        }

                        walked += length;
                    }

                    long m = minor.Nodes[k];
                    Vector2 along = line[Math.Min(k + 1, line.Length - 1)] - line[Math.Max(k - 1, 0)];
                    bool moves = !railNodes.Contains(m) && along.LengthSquared() >= 1e-6f;
                    Vector2 nodePush = Vector2.Zero;
                    bool stuck = moves && !Push(line[k], Vector2.Normalize(along), m, out nodePush);
                    run.Add((m, k, drawn[k], walked, stuck ? Vector2.Zero : nodePush, stuck || !moves));
                }

                // Eased in and out: a point moves no further than ApartSlope times its distance along the street from
                // one that does not, so the street turns aside gently rather than jumping metres between two points.
                var most = new float[run.Count];
                for (int x = 0; x < run.Count; x++) most[x] = run[x].Push.Length();
                for (int x = 1; x < run.Count; x++) most[x] = Math.Min(most[x], most[x - 1] + ApartSlope * (run[x].Along - run[x - 1].Along));
                for (int x = run.Count - 2; x >= 0; x--) most[x] = Math.Min(most[x], most[x + 1] + ApartSlope * (run[x + 1].Along - run[x].Along));

                for (int x = 0; x < run.Count; x++)
                {
                    (long m, int after, Vector2 at, float _, Vector2 push, bool stuck) = run[x];
                    if (m != 0 && stuck)
                    {
                        if (!railNodes.Contains(m)) blocked.Add(m);
                        continue;
                    }

                    float length = push.Length();
                    if (length < 0.01f || most[x] < 0.01f) continue;
                    push *= most[x] / length;
                    if (m == 0)
                    {
                        inserts.Add((minor, after, m_NextApartNode--, at + push));
                        continue;
                    }

                    if (!pushes.TryGetValue(m, out Vector2 had))
                    {
                        pushes[m] = push;
                        order.Add(m);
                    }
                    else if (Vector2.Dot(had, push) < 0f) blocked.Add(m);   // two streets through it push it opposite ways
                    else if (push.LengthSquared() < had.LengthSquared()) pushes[m] = push;   // the gentler
                }
            }

            foreach (long m in order)
            {
                if (blocked.Contains(m)) continue;
                positions[m] += pushes[m];
                PushedApart++;
            }

            // Added points, last first so the places of the earlier ones along their way still hold.
            for (int x = inserts.Count - 1; x >= 0; x--)
            {
                (Way way, int after, long id, Vector2 at) = inserts[x];
                way.Nodes.Insert(after + 1, id);
                positions[id] = at;
                PushedApart++;
            }
        }

        /// <summary>A line moved to where its street will be laid, <paramref name="offset"/> metres to its right, point for point.</summary>
        static Vector2[] AsLaid(Vector2[] line, float offset) => line.Length < 2 ? line : ImportPlacement.Lay(line, offset,
            ImportPlacement.Right(UnitOf(line[1] - line[0])) * offset, ImportPlacement.Right(UnitOf(line[line.Length - 1] - line[line.Length - 2])) * offset);

        /// <summary>A street moved aside turns off its line by at most this many metres per metre along it (about 14°).</summary>
        public const float ApartSlope = 0.25f;

        /// <summary>Spacing of the points added along a long straight stretch beside another street, metres.</summary>
        public const float ApartStep = 10f;

        /// <summary>Ids of points added beside streets: a range of their own, below the import's other made-up nodes.</summary>
        long m_NextApartNode = long.MinValue / 4;

        /// <summary>
        /// Whether the street <paramref name="major"/> stays where it is beside <paramref name="minor"/>: a
        /// railway or a more important street (<see cref="MergeRank"/>), then the wider, then the lower way id.
        /// </summary>
        static bool Outranks(int majorRank, float majorHalf, Way major, int minorRank, float minorHalf, Way minor)
        {
            if (major.Profile.Rail != null) return true;
            if (majorRank != minorRank) return majorRank < minorRank;
            if (Math.Abs(majorHalf - minorHalf) > 0.01f) return majorHalf > minorHalf;
            return major.Id < minor.Id;
        }

        /// <summary>Whether a street is one carriageway of a motorway or trunk road, and whether its traffic goes along its points.</summary>
        static bool OneWay(OsmStreetProfile p, out bool onward)
        {
            onward = p.Count(LaneType.Driving, LaneDirection.Forward) > 0;
            return p.Rail == null && KeptAsCarriageways(p.Class) && !IsLink(p) && onward != p.Count(LaneType.Driving, LaneDirection.Backward) > 0;
        }

        /// <summary>Whether two ways lie on the same deck: both on the ground, or on the same level and both bridges or both tunnels.</summary>
        static bool SameDeck(OsmStreetProfile a, OsmStreetProfile b) =>
            a.Level == b.Level && a.Bridge == b.Bridge && a.Tunnel == b.Tunnel;

        /// <summary>The nearest point of a line's pieces <paramref name="pieces"/> (by their end point's index), and the line's direction there (ties: the earlier piece).</summary>
        static Vector2 NearestOnLine(Vector2 p, Vector2[] line, (int From, int To) pieces, out Vector2 direction)
        {
            Vector2 best = line[pieces.From - 1];
            direction = Vector2.UnitX;
            float bestSq = float.MaxValue;
            for (int i = pieces.From; i <= pieces.To; i++)
            {
                Vector2 ab = line[i] - line[i - 1];
                float lengthSq = ab.LengthSquared();
                if (lengthSq < 1e-9f) continue;
                float t = Math.Max(0f, Math.Min(1f, Vector2.Dot(p - line[i - 1], ab) / lengthSq));
                Vector2 q = line[i - 1] + ab * t;
                float d = Vector2.DistanceSquared(p, q);
                if (d < bestSq)
                {
                    bestSq = d;
                    best = q;
                    direction = ab / (float)Math.Sqrt(lengthSq);
                }
            }

            return best;
        }
    }
}
