using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// One-way motorway and trunk roads and their slip roads that OSM draws closer together than the game builds them,
    /// where <see cref="KeepApart"/> moves nothing (#1238): a slip road is never moved, nor a road between two others, nor a
    /// carriageway towards the opposite one. On Lisbon's Av. Infante Dom Henrique four such roads run side by side with their
    /// lines 7 to 8.6 m apart, and two 2-lane roads with their hard shoulders need 9.4 m: the surfaces lay over each other by
    /// 1 to 2.6 m for hundreds of metres. So the roads are fitted to the room there is. Along the stretch where two overlap,
    /// the two hard shoulders that face each other give way, each by half of what the two lie over each other; where one has
    /// less than that, the other gives the rest, and both may go to nothing.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>Two roads are squeezed where their surfaces lie over each other by this much, metres.</summary>
        public const float SqueezedBy = 0.5f;

        /// <summary>... for at least this long, metres.</summary>
        public const float SqueezedFor = 20f;

        /// <summary>A narrowed stretch runs on this far past where the two overlap, metres: its widths ease out along it.</summary>
        public const float SqueezedLead = 15f;

        /// <summary>Widths are narrowed in steps of this, metres, so a few cross-sections serve every squeezed road.</summary>
        public const float SqueezedStep = 0.25f;

        /// <summary>
        /// Where the lanes of one road would still lie over the other's by this much, metres, nothing is narrowed: the two stay as
        /// mapped, and the network audit reports them.
        /// </summary>
        public const float LanesOverMost = 1.5f;

        /// <summary>An overlap smaller than this, metres, is none.</summary>
        const float SqueezedSlack = 0.1f;

        /// <summary>Roads are measured every so many metres along them.</summary>
        const float SqueezedSample = 5f;

        /// <summary>
        /// A fork's gore, where two roads that meet at a node lie over each other and are drawn as one surface, runs from that node
        /// for at least <see cref="GoreLeast"/> metres and for as long as the two still part by <see cref="GoreSlope"/> metres per
        /// metre (about 1°), looked at over <see cref="GoreWindow"/> samples. Past it two roads that run on side by side are squeezed.
        /// </summary>
        const float GoreLeast = 20f, GoreSlope = 0.02f;

        const int GoreWindow = 4;

        /// <summary>A road is followed this far along the roads it goes on as, metres, to find the forks it comes from.</summary>
        const float ChainReach = 200f;

        /// <summary>Stretches of roads narrowed beside another road (#1238).</summary>
        public int NarrowedBeside;

        /// <summary>Pairs of roads left as mapped, the lanes of one over the other's, since no narrowing fits them (#1238).</summary>
        public int LeftLyingOver;

        /// <summary>A one-way road measured along itself and along the roads it goes on as.</summary>
        sealed class SqueezedRoad
        {
            public Way Way;
            public OsmStreetProfile Profile;

            /// <summary>The points of its line and of the roads it goes on as, before and after (OSM's line, which its <c>placement</c> lies on).</summary>
            public Vector2[] Chain;

            /// <summary>Its own points in <see cref="Chain"/>, first and last.</summary>
            public int OwnFrom, OwnTo;

            /// <summary>Samples along the chain: where, which way it runs, how far along.</summary>
            public Vector2[] At, Dir;
            public float[] S;

            /// <summary>Its own samples, first and last.</summary>
            public int SampleFrom, SampleTo;

            /// <summary>The sample at each node of the chain.</summary>
            public readonly Dictionary<long, int> SampleOf = new Dictionary<long, int>();

            /// <summary>The ways of the chain, itself included.</summary>
            public readonly HashSet<Way> Ways = new HashSet<Way>();

            public Vector2 Min, Max;

            /// <summary>From OSM's line to its left and right edges, metres.</summary>
            public float Left, Right;

            public readonly List<SqueezedStretch> Stretches = new List<SqueezedStretch>();
        }

        /// <summary>A stretch of a road, metres along it, and how much its left and right shoulders give way.</summary>
        struct SqueezedStretch
        {
            public float From, To, Left, Right;
        }

        /// <summary>A run of a road's samples beside another road that lies over it: the most by which, and on which side of each.</summary>
        struct SqueezedRun
        {
            public int From, To;
            public float Most;
            public bool Right, OtherRight;
        }

        /// <summary>
        /// Narrows the shoulders of one-way motorway and trunk roads and slip roads that still lie over each other on one level
        /// once the streets are kept apart (<see cref="KeepApart"/>, <see cref="KeepLevelsApart"/>). Two roads are taken where they
        /// run side by side within 20° on the same level (both on the ground, or the same <c>layer</c> and both bridges or both
        /// tunnels: roads stacked over each other are never squeezed), their surfaces over each other by
        /// <see cref="SqueezedBy"/> for <see cref="SqueezedFor"/>, outside the gore of a fork they share. Each way is cut at the
        /// ends of the stretch, <see cref="SqueezedLead"/> beyond it where it has the length, and the stretch is given the
        /// narrowed profile; its lanes stay on OSM's line. Found from the lines as they are and made at the end, in the order
        /// of the ways, so the result depends only on the data.
        /// </summary>
        void NarrowSqueezed(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            NarrowedBeside = 0;
            LeftLyingOver = 0;
            var roads = new List<SqueezedRoad>();
            var endsAt = new Dictionary<long, List<Way>>();
            float widest = 0f;
            foreach (Way way in ways)
            {
                OsmStreetProfile p = way.Profile;
                if (p == null || p.Rail != null || way.Nodes == null || way.Nodes.Count < 2) continue;
                if (!KeptAsCarriageways(p.Class) || !ImportPlacement.IsOneWay(p.Lanes) || !AllPlaced(way, positions)) continue;
                if (new HashSet<long>(way.Nodes).Count != way.Nodes.Count) continue;   // through one node twice
                foreach (long end in new[] { way.Nodes[0], way.Nodes[way.Nodes.Count - 1] })
                {
                    if (!endsAt.TryGetValue(end, out List<Way> at)) endsAt[end] = at = new List<Way>();
                    at.Add(way);
                }

                roads.Add(new SqueezedRoad { Way = way, Profile = p, Left = Extent(p, false), Right = Extent(p, true) });
                widest = Math.Max(widest, Math.Max(Extent(p, false), Extent(p, true)));
            }

            var grid = new RoadSpatialGrid(SearchCell);
            for (int i = 0; i < roads.Count; i++)
            {
                Sample(roads[i], endsAt, positions);
                SqueezedRoad r = roads[i];
                if ((r.Max.X - r.Min.X) * (r.Max.Y - r.Min.Y) > 4096f * 200f * 200f) continue;   // kilometres across: left alone
                grid.Add(i, r.Min.X, r.Min.Y, r.Max.X, r.Max.Y);
            }

            var nearby = new List<int>();
            float reach = 2f * widest;
            for (int i = 0; i < roads.Count; i++)
            {
                SqueezedRoad a = roads[i];
                grid.Query(a.Min.X - reach, a.Min.Y - reach, a.Max.X + reach, a.Max.Y + reach, nearby);
                nearby.Sort();
                foreach (int j in nearby)
                {
                    if (j <= i) continue;
                    SqueezedRoad b = roads[j];
                    if (a.Way.Id == b.Way.Id || !SameDeck(a.Profile, b.Profile) || a.Ways.Contains(b.Way) || b.Ways.Contains(a.Way)) continue;
                    if (b.Min.X - reach > a.Max.X || b.Max.X + reach < a.Min.X || b.Min.Y - reach > a.Max.Y || b.Max.Y + reach < a.Min.Y) continue;
                    List<SqueezedRun> onA = RunsBeside(a, b, out bool[] goreA), onB = RunsBeside(b, a, out bool[] goreB);
                    float most = 0f;
                    bool squeezed = false, right = false, otherRight = false;
                    foreach (SqueezedRun run in onA) Count(a, run, false);
                    foreach (SqueezedRun run in onB) Count(b, run, true);
                    void Count(SqueezedRoad on, SqueezedRun run, bool swapped)
                    {
                        if (run.Most < SqueezedBy || on.S[run.To] - on.S[run.From] < SqueezedFor) return;
                        squeezed = true;
                        if (run.Most <= most) return;
                        most = run.Most;
                        right = swapped ? run.OtherRight : run.Right;
                        otherRight = swapped ? run.Right : run.OtherRight;
                    }

                    if (!squeezed) continue;
                    if (!Fit(a.Profile, right, b.Profile, otherRight, most, out float giveA, out float giveB))
                    {
                        LeftLyingOver++;
                        continue;
                    }

                    foreach (SqueezedRun run in onA) Keep(a, run, goreA, run.Right, giveA);
                    foreach (SqueezedRun run in onB) Keep(b, run, goreB, run.Right, giveB);
                }
            }

            // The ways cut at their stretches, each stretch with its narrowed profile.
            var narrowed = new Dictionary<(OsmStreetProfile, int, int), OsmStreetProfile>();
            var cut = new Dictionary<Way, List<Way>>();
            foreach (SqueezedRoad road in roads)
            {
                if (road.Stretches.Count == 0) continue;
                List<Way> parts = Narrowed(road, positions, narrowed);
                if (parts != null) cut[road.Way] = parts;
            }

            if (cut.Count == 0) return;
            var result = new List<Way>(ways.Count + 2 * cut.Count);
            foreach (Way way in ways)
            {
                if (cut.TryGetValue(way, out List<Way> parts)) result.AddRange(parts);
                else result.Add(way);
            }

            ways.Clear();
            ways.AddRange(result);
        }

        /// <summary>From OSM's line to a road's left or right edge, metres (<see cref="OsmStreetProfile.PlacementOffset"/>).</summary>
        static float Extent(OsmStreetProfile p, bool right) => p.TotalWidth * 0.5f + (right ? p.PlacementOffset : -p.PlacementOffset);

        /// <summary>The hard shoulders at a road's left or right edge, outside everything else, metres.</summary>
        static float ShoulderAt(OsmStreetProfile p, bool right)
        {
            float width = 0f;
            for (int k = 0; k < p.Lanes.Count; k++)
            {
                OsmLane lane = p.Lanes[right ? p.Lanes.Count - 1 - k : k];
                if (lane.Type != LaneType.Shoulder) break;
                width += lane.Width;
            }

            return width;
        }

        /// <summary>
        /// How much the shoulders of two roads that lie over each other by <paramref name="over"/> give way, <paramref name="a"/>'s
        /// at its right or left and <paramref name="b"/>'s at the side towards it: each half, and where one has less, the other the
        /// rest. False where the lanes would still lie over each other by <see cref="LanesOverMost"/>: nothing is narrowed then.
        /// </summary>
        static bool Fit(OsmStreetProfile a, bool right, OsmStreetProfile b, bool otherRight, float over, out float giveA, out float giveB)
        {
            float shoulderA = ShoulderAt(a, right), shoulderB = ShoulderAt(b, otherRight);
            giveA = giveB = 0f;
            if (over - shoulderA - shoulderB >= LanesOverMost) return false;
            giveA = Math.Min(shoulderA, over * 0.5f);
            giveB = Math.Min(shoulderB, over - giveA);
            giveA = Math.Min(shoulderA, over - giveB);
            return giveA + giveB > 0f;
        }

        /// <summary>Notes a run of a road as a stretch to narrow, run on past its ends by <see cref="SqueezedLead"/> but never into a gore.</summary>
        static void Keep(SqueezedRoad road, SqueezedRun run, bool[] gore, bool right, float give)
        {
            if (give <= 0f) return;
            int from = run.From, to = run.To;
            while (from > road.SampleFrom && !gore[from - 1] && road.S[run.From] - road.S[from - 1] <= SqueezedLead) from--;
            while (to < road.SampleTo && !gore[to + 1] && road.S[to + 1] - road.S[run.To] <= SqueezedLead) to++;
            float start = road.S[road.SampleFrom];
            road.Stretches.Add(new SqueezedStretch
            {
                From = road.S[from] - start, To = road.S[to] - start, Left = right ? 0f : give, Right = right ? give : 0f,
            });
        }

        /// <summary>
        /// A road's line with the roads it goes on as at both ends (the straightest one-way road of its kind that ends at its end
        /// node, within 20°), <see cref="ChainReach"/> each way, and samples every <see cref="SqueezedSample"/> along it.
        /// </summary>
        static void Sample(SqueezedRoad road, Dictionary<long, List<Way>> endsAt, Dictionary<long, Vector2> positions)
        {
            var nodes = new List<long>(road.Way.Nodes);
            road.Ways.Add(road.Way);
            int before = 0;
            for (int end = 0; end < 2; end++)
            {
                Way last = road.Way;
                float walked = 0f;
                for (int hop = 0; hop < 8 && walked < ChainReach; hop++)
                {
                    long node = end == 0 ? nodes[0] : nodes[nodes.Count - 1];
                    long inner = end == 0 ? nodes[1] : nodes[nodes.Count - 2];
                    Vector2 onward = UnitOf(positions[node] - positions[inner]);
                    Way next = null;
                    float best = ApartCosine;
                    bool nextFromStart = false;
                    if (!endsAt.TryGetValue(node, out List<Way> candidates)) break;
                    foreach (Way w in candidates)
                    {
                        if (road.Ways.Contains(w)) continue;
                        bool fromStart = w.Nodes[0] == node;
                        long second = fromStart ? w.Nodes[1] : w.Nodes[w.Nodes.Count - 2];
                        float along = Vector2.Dot(onward, UnitOf(positions[second] - positions[node]));
                        // Its own kind first (a carriageway goes on as a carriageway, not as the slip road that leaves it), then the straightest.
                        if (along < ApartCosine) continue;
                        bool kind = IsLink(w.Profile) == IsLink(last.Profile), had = next != null && IsLink(next.Profile) == IsLink(last.Profile);
                        if (next != null && (had && !kind || had == kind && along <= best)) continue;
                        next = w;
                        best = along;
                        nextFromStart = fromStart;
                    }

                    if (next == null) break;
                    road.Ways.Add(next);
                    last = next;
                    for (int k = 1; k < next.Nodes.Count && walked < ChainReach; k++)
                    {
                        long n = nextFromStart ? next.Nodes[k] : next.Nodes[next.Nodes.Count - 1 - k];
                        long prev = end == 0 ? nodes[0] : nodes[nodes.Count - 1];
                        if (nodes.Contains(n)) { walked = ChainReach; break; }   // round a loop
                        walked += Vector2.Distance(positions[prev], positions[n]);
                        if (end == 0)
                        {
                            nodes.Insert(0, n);
                            before++;
                        }
                        else nodes.Add(n);
                    }
                }
            }

            road.Chain = new Vector2[nodes.Count];
            for (int k = 0; k < nodes.Count; k++) road.Chain[k] = positions[nodes[k]];
            road.OwnFrom = before;
            road.OwnTo = before + road.Way.Nodes.Count - 1;

            var at = new List<Vector2>();
            var dir = new List<Vector2>();
            var s = new List<float>();
            float length = 0f;
            for (int k = 0; k < nodes.Count; k++)
            {
                Vector2 d = UnitOf(road.Chain[Math.Min(k + 1, nodes.Count - 1)] - road.Chain[k < nodes.Count - 1 ? k : k - 1]);
                road.SampleOf[nodes[k]] = at.Count;
                if (k == road.OwnFrom) road.SampleFrom = at.Count;
                if (k == road.OwnTo) road.SampleTo = at.Count;
                at.Add(road.Chain[k]);
                dir.Add(d);
                s.Add(length);
                if (k == nodes.Count - 1) break;
                float piece = Vector2.Distance(road.Chain[k], road.Chain[k + 1]);
                int steps = (int)Math.Ceiling(piece / SqueezedSample);
                for (int step = 1; step < steps; step++)
                {
                    at.Add(Vector2.Lerp(road.Chain[k], road.Chain[k + 1], step / (float)steps));
                    dir.Add(d);
                    s.Add(length + piece * step / steps);
                }

                length += piece;
            }

            road.At = at.ToArray();
            road.Dir = dir.ToArray();
            road.S = s.ToArray();
            road.Min = new Vector2(float.MaxValue);
            road.Max = new Vector2(float.MinValue);
            for (int k = road.OwnFrom; k <= road.OwnTo; k++)
            {
                road.Min = Vector2.Min(road.Min, road.Chain[k]);
                road.Max = Vector2.Max(road.Max, road.Chain[k]);
            }
        }

        /// <summary>
        /// The runs of <paramref name="a"/>'s own samples where it runs beside <paramref name="b"/> itself (within 20°, not past its
        /// end, their lines <see cref="TwinReach"/> apart or more) and the two lie over each other, outside the gores of the forks
        /// the two share (<paramref name="gore"/>, for each of a's samples).
        /// </summary>
        static List<SqueezedRun> RunsBeside(SqueezedRoad a, SqueezedRoad b, out bool[] gore)
        {
            int n = a.At.Length;
            var apart = new float[n];
            var over = new float[n];
            var beside = new bool[n];
            var own = new bool[n];
            var right = new bool[n];
            var otherRight = new bool[n];
            gore = new bool[n];
            float reach = a.Left + a.Right + b.Left + b.Right;
            Vector2 min = new Vector2(float.MaxValue), max = new Vector2(float.MinValue);
            foreach (Vector2 q in b.Chain)
            {
                min = Vector2.Min(min, q);
                max = Vector2.Max(max, q);
            }

            for (int k = 0; k < n; k++)
            {
                Vector2 p = a.At[k];
                apart[k] = float.MaxValue;
                if (p.X < min.X - reach || p.X > max.X + reach || p.Y < min.Y - reach || p.Y > max.Y + reach) continue;
                Vector2 q = NearestOnChain(p, b.Chain, out Vector2 direction, out int piece);
                float d = Vector2.Distance(p, q);
                apart[k] = d;
                if (d > 1e-3f && Math.Abs(Vector2.Dot((p - q) / d, direction)) > 0.5f) continue;   // past its end, not beside it
                beside[k] = true;
                right[k] = Vector2.Dot(q - p, ImportPlacement.Right(a.Dir[k])) > 0f;
                otherRight[k] = Vector2.Dot(p - q, ImportPlacement.Right(direction)) > 0f;
                over[k] = (right[k] ? a.Right : a.Left) + (otherRight[k] ? b.Right : b.Left) - d;
                own[k] = piece > b.OwnFrom && piece <= b.OwnTo && d >= TwinReach && Math.Abs(Vector2.Dot(a.Dir[k], direction)) >= ApartCosine;
            }

            // The gores: from each node the two chains share, along a for as long as the two still part.
            foreach (KeyValuePair<long, int> node in a.SampleOf)
            {
                if (!b.SampleOf.ContainsKey(node.Key)) continue;
                for (int step = -1; step <= 1; step += 2)
                {
                    for (int k = node.Value; k >= 0 && k < n; k += step)
                    {
                        if (!beside[k] || over[k] <= 0f) break;
                        gore[k] = true;
                        int ahead = k + step * GoreWindow;
                        if (ahead < 0 || ahead >= n) continue;   // its end: the gore runs to it
                        if (Math.Abs(a.S[k] - a.S[node.Value]) >= GoreLeast && apart[ahead] - apart[k] < GoreSlope * Math.Abs(a.S[ahead] - a.S[k])) break;
                    }
                }
            }

            var runs = new List<SqueezedRun>();
            int from = -1;
            for (int k = a.SampleFrom; k <= a.SampleTo + 1; k++)
            {
                bool on = k <= a.SampleTo && own[k] && !gore[k] && over[k] > SqueezedSlack;
                if (on && from >= 0 && (right[k] != right[from] || otherRight[k] != otherRight[from])) on = false;   // the other changes side: a new run
                if (on)
                {
                    if (from < 0) from = k;
                    continue;
                }

                if (from < 0) continue;
                var run = new SqueezedRun { From = from, To = k - 1, Right = right[from], OtherRight = otherRight[from] };
                for (int m = from; m < k; m++) run.Most = Math.Max(run.Most, over[m]);
                runs.Add(run);
                from = k <= a.SampleTo && own[k] && !gore[k] && over[k] > SqueezedSlack ? k : -1;
            }

            return runs;
        }

        /// <summary>The nearest point of a line, the line's direction there and the piece it lies on (by its end point's index; ties: the earlier).</summary>
        static Vector2 NearestOnChain(Vector2 p, Vector2[] line, out Vector2 direction, out int piece)
        {
            Vector2 best = line[0];
            direction = Vector2.UnitX;
            piece = 1;
            float bestSq = float.MaxValue;
            for (int i = 1; i < line.Length; i++)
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
                    piece = i;
                }
            }

            return best;
        }

        /// <summary>
        /// A way cut at its squeezed stretches: those that touch or lie within two of the shortest pieces of each other are one,
        /// narrowed by the most any of them asks, and one that ends as near to the way's end runs to it. Each cut is at a node
        /// the way has within 5 m, else at one put there. Null where nothing is left to narrow.
        /// </summary>
        List<Way> Narrowed(SqueezedRoad road, Dictionary<long, Vector2> positions, Dictionary<(OsmStreetProfile, int, int), OsmStreetProfile> profiles)
        {
            Way way = road.Way;
            float length = road.S[road.SampleTo] - road.S[road.SampleFrom], join = 2f * MinPiece;
            road.Stretches.Sort((x, y) => x.From.CompareTo(y.From));
            var stretches = new List<SqueezedStretch>();
            foreach (SqueezedStretch s in road.Stretches)
            {
                SqueezedStretch stretch = s;
                if (stretch.From < join) stretch.From = 0f;
                if (length - stretch.To < join) stretch.To = length;
                if (stretches.Count > 0 && stretch.From - stretches[stretches.Count - 1].To < join)
                {
                    SqueezedStretch had = stretches[stretches.Count - 1];
                    had.To = Math.Max(had.To, stretch.To);
                    had.Left = Math.Max(had.Left, stretch.Left);
                    had.Right = Math.Max(had.Right, stretch.Right);
                    stretches[stretches.Count - 1] = had;
                }
                else stretches.Add(stretch);
            }

            // Cut from the far end back, so the places of the earlier cuts along the way still hold.
            var cuts = new List<(long From, long To, OsmStreetProfile Profile)>();
            for (int k = stretches.Count - 1; k >= 0; k--)
            {
                SqueezedStretch s = stretches[k];
                int left = Steps(ShoulderAt(way.Profile, false), s.Left), right = Steps(ShoulderAt(way.Profile, true), s.Right);
                if (left == 0 && right == 0 || s.To - s.From < MinPiece) continue;
                if (!profiles.TryGetValue((way.Profile, left, right), out OsmStreetProfile profile))
                {
                    profiles[(way.Profile, left, right)] = profile = WithShoulders(way.Profile, left * SqueezedStep, right * SqueezedStep);
                }

                long to = s.To >= length ? way.Nodes[way.Nodes.Count - 1] : CutAt(way, positions, s.To);
                long from = s.From <= 0f ? way.Nodes[0] : CutAt(way, positions, s.From);
                cuts.Insert(0, (from, to, profile));
            }

            if (cuts.Count == 0) return null;
            var parts = new List<Way>();
            int at = 0;
            foreach ((long from, long to, OsmStreetProfile profile) in cuts)
            {
                int i = way.Nodes.IndexOf(from), j = way.Nodes.IndexOf(to);
                if (i < at || j <= i) continue;
                if (i > at) parts.Add(Part(way, at, i, way.Profile));
                Way part = Part(way, i, j, profile);
                parts.Add(part);
                at = j;
                NarrowedBeside++;
            }

            if (parts.Count == 0) return null;
            if (at < way.Nodes.Count - 1) parts.Add(Part(way, at, way.Nodes.Count - 1, way.Profile));
            foreach (Way part in parts) part.Part = way.Part;
            return parts;
        }

        /// <summary>
        /// By how many <see cref="SqueezedStep"/> a shoulder <paramref name="width"/> wide narrows to give way by
        /// <paramref name="give"/>: rounded up, and all of it where less than a shoulder's least width would be left.
        /// </summary>
        static int Steps(float width, float give)
        {
            if (give <= 0f || width <= 0f) return 0;
            float left = (float)Math.Floor((width - give) / SqueezedStep + 1e-3f) * SqueezedStep;
            if (left < LaneType.Shoulder.MinWidth()) left = 0f;
            return (int)Math.Round((width - left) / SqueezedStep);
        }

        /// <summary>The way's node <paramref name="distance"/> metres along it: one it has within 5 m, else one put there.</summary>
        long CutAt(Way way, Dictionary<long, Vector2> positions, float distance)
        {
            float along = 0f;
            for (int k = 1; k < way.Nodes.Count; k++)
            {
                Vector2 a = positions[way.Nodes[k - 1]], b = positions[way.Nodes[k]];
                float piece = Vector2.Distance(a, b);
                if (along + piece < distance - 1e-3f && k < way.Nodes.Count - 1)
                {
                    along += piece;
                    continue;
                }

                if (distance - along <= 5f) return way.Nodes[k - 1];
                if (along + piece - distance <= 5f) return way.Nodes[k];
                long node = m_NextApartNode--;
                positions[node] = a + (b - a) * ((distance - along) / piece);
                way.Nodes.Insert(k, node);
                return node;
            }

            return way.Nodes[way.Nodes.Count - 1];
        }

        /// <summary>
        /// A road's profile with its outer shoulders narrower by <paramref name="left"/> and <paramref name="right"/> metres, from
        /// the edge inwards, a shoulder with nothing left taken out. OSM's line stays where it lay among the lanes
        /// (<see cref="OsmStreetProfile.PlacementOffset"/>), so the driving lanes do not move.
        /// </summary>
        static OsmStreetProfile WithShoulders(OsmStreetProfile p, float left, float right)
        {
            var widths = new float[p.Lanes.Count];
            for (int k = 0; k < widths.Length; k++) widths[k] = p.Lanes[k].Width;
            for (int side = 0; side < 2; side++)
            {
                float give = side == 0 ? left : right;
                for (int k = 0; k < widths.Length && give > 1e-4f; k++)
                {
                    int lane = side == 0 ? k : widths.Length - 1 - k;
                    if (p.Lanes[lane].Type != LaneType.Shoulder) break;
                    float taken = Math.Min(widths[lane], give);
                    widths[lane] -= taken;
                    give -= taken;
                }
            }

            return WithWidths(p, widths);
        }

        /// <summary>A road's profile with its strips as wide as <paramref name="widths"/> (none: taken out), OSM's line where it lay among them.</summary>
        static OsmStreetProfile WithWidths(OsmStreetProfile p, float[] widths)
        {
            // Where OSM's line lies from the left edge, and from the left edge of the narrowed road: in the same strip, as far across it.
            float line = p.TotalWidth * 0.5f - p.PlacementOffset, x = 0f, y = 0f, moved = float.NaN;
            for (int k = 0; k < widths.Length; k++)
            {
                float w = p.Lanes[k].Width;
                if (float.IsNaN(moved) && line <= x + w + 1e-4f) moved = line <= x ? y + (line - x) : y + (w > 1e-6f ? (line - x) / w * widths[k] : 0f);
                x += w;
                y += widths[k];
            }

            if (float.IsNaN(moved)) moved = y + (line - x);   // right of the road
            OsmStreetProfile c = Copy(p);
            c.Lit = p.Lit;
            c.LaneControl = p.LaneControl;
            c.Crossover = p.Crossover;
            c.Lanes.Clear();
            for (int k = 0; k < widths.Length; k++)
            {
                if (widths[k] < 1e-3f) continue;
                OsmLane lane = p.Lanes[k];
                lane.Width = widths[k];
                c.Lanes.Add(lane);
            }

            c.PlacementOffset = c.TotalWidth * 0.5f - moved;
            return c;
        }
    }
}
