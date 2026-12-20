using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>Why the game's network is cut where OSM's way goes on (#1240).</summary>
    public enum BreakCause
    {
        /// <summary>The import refused the piece OSM goes on by.</summary>
        RefusedPiece,

        /// <summary>The game built both sides, but as two nodes, not joined.</summary>
        LostJoin,

        /// <summary>OSM's place is a gore (a diverge or a merge) and the game's node there lacks one of its sides.</summary>
        OneSidedGore,

        /// <summary>OSM's piece is not built, and a road the other way lies on it: the import took it for a duplicate.</summary>
        SkippedDuplicate,

        /// <summary>Lanes run along only part of OSM's piece: it was built in part.</summary>
        PartialBuild,

        /// <summary>The lanes on both sides meet at one node, and no turn joins them.</summary>
        MissingTurn,

        /// <summary>A lane beside the one the route is on turns the right way, and the route cannot change into it.</summary>
        MissingLaneChange,

        /// <summary>None of the above.</summary>
        Unknown,
    }

    /// <summary>What the audit saw where a route's lanes stop following OSM's way (#1240): the facts a <see cref="BreakCause"/> is read from.</summary>
    public struct BreakEvidence
    {
        /// <summary>Of the points sampled along OSM's next piece, how many have game lanes running its way, and how many were sampled.</summary>
        public int Carried, Samples;

        /// <summary>The import's reason for refusing that piece (the road editor's problem), null when it was not refused.</summary>
        public string Refusal;

        /// <summary>
        /// The import built nothing of that piece (refused whole, not as a duplicate of a road there): lanes found on
        /// its points are another road's, at a junction beside it or on another level, never its own (#1248).
        /// </summary>
        public bool Unbuilt;

        /// <summary>Game lanes running the other way lie on the piece's points.</summary>
        public bool OppositeLanes;

        /// <summary>OSM's place there is a gore (three one-way piece ends: one in and two out, or two in and one out).</summary>
        public bool OsmGore;

        /// <summary>Piece ends OSM has at the place.</summary>
        public int OsmArms;

        /// <summary>Arms carrying cars of the game's node nearest the place, -1 for no node near.</summary>
        public int GameArms;

        /// <summary>A lane the route reached ends at the node where the next piece's lanes start.</summary>
        public bool Joined;

        /// <summary>A lane of the reached lane's segment, the same way, has a turn into the next piece's lanes.</summary>
        public bool SiblingTurns;
    }

    /// <summary>
    /// Where a failed route breaks and why (#1240), without Unity: the first point of OSM's way the game's lanes no
    /// longer follow, the cause read from what lies there, and the table of breaks ranked by how many routes each cuts.
    /// </summary>
    public static class RouteBreaks
    {
        /// <summary>The names of the causes in breaks.tsv and summary.txt, in <see cref="BreakCause"/>'s order.</summary>
        public static readonly string[] Names =
        {
            "refused-piece", "lost-join", "one-sided-gore", "skipped-duplicate", "partial-build", "missing-turn", "missing-lane-change", "unknown",
        };

        public static string Name(BreakCause cause) => Names[(int)cause];

        /// <summary>
        /// Along OSM's way, piece by piece: which pieces the route's lanes reached. The way is cut just past the last
        /// reached piece, at the next one (0 when none was reached: at the start); -1 when the last piece is reached
        /// too (the game's lanes follow OSM's way to its end, so the cut is not on it).
        /// </summary>
        public static int FirstCut(IReadOnlyList<bool> reached)
        {
            int last = -1;
            for (int i = 0; i < reached.Count; i++)
            {
                if (reached[i]) last = i;
            }

            return last == reached.Count - 1 && reached.Count > 0 ? -1 : last + 1;
        }

        /// <summary>
        /// As <see cref="FirstCut(IReadOnlyList{bool})"/>, with the pieces the import built nothing of (<paramref name="unbuilt"/>,
        /// #1248): no route passes one, so the way is cut at the first of them at the latest, whatever lanes of other
        /// roads lie near the pieces after it (a short piece at a gore, a road beside it or on another level).
        /// </summary>
        public static int FirstCut(IReadOnlyList<bool> reached, IReadOnlyList<bool> unbuilt)
        {
            int stop = -1;
            for (int i = 0; i < reached.Count && i < unbuilt.Count; i++)
            {
                if (!unbuilt[i]) continue;
                stop = i;
                break;
            }

            if (stop < 0) return FirstCut(reached);
            int last = -1;
            for (int i = 0; i < stop; i++)
            {
                if (reached[i]) last = i;
            }

            return last + 1;
        }

        /// <summary>The cause of a break, from what the audit saw there.</summary>
        public static BreakCause Classify(in BreakEvidence e)
        {
            bool sideMissing = e.OsmGore && e.GameArms >= 0 && e.GameArms < e.OsmArms;
            bool carried = !e.Unbuilt && e.Samples > 0 && e.Carried == e.Samples;
            if (!carried)
            {
                if (sideMissing) return BreakCause.OneSidedGore;
                if (e.Refusal != null) return e.Refusal == "Duplicate" ? BreakCause.SkippedDuplicate : BreakCause.RefusedPiece;
                if (e.Carried > 0) return BreakCause.PartialBuild;
                if (e.OppositeLanes) return BreakCause.SkippedDuplicate;
                return BreakCause.Unknown;
            }

            if (!e.Joined) return BreakCause.LostJoin;
            if (e.SiblingTurns) return BreakCause.MissingLaneChange;
            if (sideMissing) return BreakCause.OneSidedGore;
            return BreakCause.MissingTurn;
        }
    }

    /// <summary>One break in breaks.tsv: a place where the game's network is cut, its cause, and the routes it cuts.</summary>
    public sealed class RouteBreak
    {
        public float X, Z;
        public BreakCause Cause;

        /// <summary>The game's node there (its entity's index), -1 for none.</summary>
        public int Node = -1;

        /// <summary>The game's segments on either side (entity indices), -1 for none.</summary>
        public int SegmentBefore = -1, SegmentAfter = -1;

        /// <summary>OSM's ways on either side, 0 when not known.</summary>
        public long WayBefore, WayAfter;

        public int RoutesCut;
        public string Detail;

        /// <summary>The row's rank in breaks.tsv, 1 for the first; 0 until the file is written (the drive pass names it, #1240).</summary>
        public int Rank;
    }

    /// <summary>The breaks of the failed routes, one row a place and cause, ranked by the routes each cuts (#1240).</summary>
    public sealed class RouteBreakTable
    {
        public const string Header = "rank\tx\tz\tcause\troutes_cut\tnode\tsegment_before\tsegment_after\tosm_way_before\tosm_way_after\tosm_qa\tdetail";

        readonly List<RouteBreak> m_Rows = new List<RouteBreak>();
        readonly Dictionary<long, int> m_Index = new Dictionary<long, int>();

        public int Count => m_Rows.Count;

        /// <summary>
        /// Counts one route cut at OSM's place <paramref name="osmNode"/> for <paramref name="cause"/>: a new row the first
        /// time (made by <paramref name="make"/>), else one more route on that row. Returns the row.
        /// </summary>
        public RouteBreak Cut(int osmNode, BreakCause cause, Func<RouteBreak> make)
        {
            long key = ((long)osmNode << 4) | (long)cause;
            if (!m_Index.TryGetValue(key, out int row))
            {
                RouteBreak made = make();
                made.Cause = cause;
                made.RoutesCut = 0;
                row = m_Rows.Count;
                m_Rows.Add(made);
                m_Index[key] = row;
            }

            m_Rows[row].RoutesCut++;
            return m_Rows[row];
        }

        /// <summary>The rows, most routes cut first; ties west to east, then south to north, then by cause. The same every run.</summary>
        public List<RouteBreak> Ranked() =>
            m_Rows.OrderByDescending(r => r.RoutesCut).ThenBy(r => r.X).ThenBy(r => r.Z).ThenBy(r => (int)r.Cause).ToList();

        /// <summary>
        /// One row of breaks.tsv. The <c>osm_qa</c> column is for the OSM QA tool's word on the place (#1241), "-" until
        /// it is joined in.
        /// </summary>
        public static string Line(int rank, RouteBreak b, string osmQa = null) => string.Format(CultureInfo.InvariantCulture,
            "{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10}\t{11}",
            rank, b.X, b.Z, RouteBreaks.Name(b.Cause), b.RoutesCut, b.Node, b.SegmentBefore, b.SegmentAfter,
            b.WayBefore, b.WayAfter, string.IsNullOrEmpty(osmQa) ? "-" : AuditTsv.Clean(osmQa), AuditTsv.Clean(b.Detail));

        /// <summary>Routes cut, by cause, in <see cref="BreakCause"/>'s order.</summary>
        public int[] RoutesByCause()
        {
            var counts = new int[RouteBreaks.Names.Length];
            foreach (RouteBreak b in m_Rows) counts[(int)b.Cause] += b.RoutesCut;
            return counts;
        }

        /// <summary>Places (rows), by cause.</summary>
        public int[] PlacesByCause()
        {
            var counts = new int[RouteBreaks.Names.Length];
            foreach (RouteBreak b in m_Rows) counts[(int)b.Cause]++;
            return counts;
        }
    }

    /// <summary>What became of one sampled exit-to-entry route that OSM joins (#1240).</summary>
    public enum RouteOutcome
    {
        /// <summary>The pathfinder found it.</summary>
        Found,

        /// <summary>The lanes join, the pathfinder did not find it, and found it without its hierarchy.</summary>
        PathfinderHierarchy,

        /// <summary>The lanes join, and the pathfinder found it neither with its hierarchy nor without.</summary>
        Pathfinder,

        /// <summary>The lanes do not join, where OSM's way runs without refused pieces: the network is cut.</summary>
        Network,

        /// <summary>The lanes do not join, and OSM joins the two only through pieces the import refused.</summary>
        Refused,
    }

    /// <summary>The attributed breakdown of the sampled routes, for summary.txt (#1240).</summary>
    public sealed class RouteAttribution
    {
        readonly int[] m_Outcomes = new int[5];
        readonly int[] m_NetworkCauses = new int[RouteBreaks.Names.Length];
        readonly int[] m_RefusedCauses = new int[RouteBreaks.Names.Length];

        /// <summary>Routes OSM has no way for either (none expected), and routes where OSM's way was not found for the walk.</summary>
        public int OsmNone, NoOsmPath;

        /// <summary>
        /// Routes found where OSM has no way: through a join OSM does not have, such as a road joined to one it crosses on another
        /// level. Not among the routes OSM joins, so a false join the import stops making takes nothing from the yardstick (#1238).
        /// </summary>
        public int FoundOsmNone;

        /// <summary>A route the pathfinder found: one OSM joins, or one more <see cref="FoundOsmNone"/>.</summary>
        public void AddFound(bool osmJoins)
        {
            if (osmJoins) Add(RouteOutcome.Found);
            else FoundOsmNone++;
        }

        public int Count(RouteOutcome outcome) => m_Outcomes[(int)outcome];

        public int NetworkCause(BreakCause cause) => m_NetworkCauses[(int)cause];

        public int Joined => m_Outcomes.Sum();

        public void Add(RouteOutcome outcome, BreakCause cause = BreakCause.Unknown)
        {
            m_Outcomes[(int)outcome]++;
            if (outcome == RouteOutcome.Network) m_NetworkCauses[(int)cause]++;
            else if (outcome == RouteOutcome.Refused) m_RefusedCauses[(int)cause]++;
        }

        static string Share(int n, int of) => of <= 0 ? "-" : (100.0 * n / of).ToString("0.0", CultureInfo.InvariantCulture) + " %";

        /// <summary>The breakdown, a line each, indented under a heading the caller writes.</summary>
        public List<string> Lines()
        {
            int joined = Joined;
            var lines = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "  routes OSM joins: {0}; found {1} ({2})", joined, Count(RouteOutcome.Found), Share(Count(RouteOutcome.Found), joined)),
                string.Format(CultureInfo.InvariantCulture, "  pathfinder at fault (the lanes join): {0} ({1}); of them {2} found without the hierarchy, {3} not found either way",
                    Count(RouteOutcome.PathfinderHierarchy) + Count(RouteOutcome.Pathfinder),
                    Share(Count(RouteOutcome.PathfinderHierarchy) + Count(RouteOutcome.Pathfinder), joined),
                    Count(RouteOutcome.PathfinderHierarchy), Count(RouteOutcome.Pathfinder)),
                string.Format(CultureInfo.InvariantCulture, "  network at fault (the lanes do not join): {0} ({1}), by cause of the first break on OSM's way:",
                    Count(RouteOutcome.Network), Share(Count(RouteOutcome.Network), joined)),
            };
            for (int c = 0; c < RouteBreaks.Names.Length; c++)
            {
                if (m_NetworkCauses[c] > 0) lines.Add(string.Format(CultureInfo.InvariantCulture, "    {0,-22} {1,8}", RouteBreaks.Names[c], m_NetworkCauses[c]));
            }

            lines.Add(string.Format(CultureInfo.InvariantCulture, "  refused (OSM joins them only through pieces the import refused): {0} ({1})",
                Count(RouteOutcome.Refused), Share(Count(RouteOutcome.Refused), joined)));
            lines.Add("  OSM data (the QA tool's word on the break, #1241): not joined yet; breaks.tsv has an osm_qa column for it");
            lines.Add(string.Format(CultureInfo.InvariantCulture, "  none where OSM has no way either: {0}; failed routes whose OSM way was not walked: {1}", OsmNone, NoOsmPath));
            lines.Add(string.Format(CultureInfo.InvariantCulture, "  found where OSM has no way (through joins OSM does not have, not counted above): {0}", FoundOsmNone));
            return lines;
        }
    }

    /// <summary>How many sampled routes run along each road segment, and how many are cut on it (#1240), for segments.tsv.</summary>
    public sealed class SegmentRoutes
    {
        public const string Header = "segment\tx\tz\tclass\tkind\troutes\troutes_cut";

        readonly int[] m_Routes, m_Cut;

        public SegmentRoutes(int segments)
        {
            m_Routes = new int[Math.Max(0, segments)];
            m_Cut = new int[Math.Max(0, segments)];
        }

        public int Count => m_Routes.Length;

        public int Routes(int segment) => m_Routes[segment];

        public int Cut(int segment) => m_Cut[segment];

        /// <summary>Counts one route along each of <paramref name="segments"/>, each segment once however often it comes.</summary>
        public void AddRoute(IEnumerable<int> segments)
        {
            var seen = new HashSet<int>();
            foreach (int s in segments)
            {
                if (s >= 0 && s < m_Routes.Length && seen.Add(s)) m_Routes[s]++;
            }
        }

        public void AddCut(int segment)
        {
            if (segment >= 0 && segment < m_Cut.Length) m_Cut[segment]++;
        }

        /// <summary>Mainline, link (a motorway or trunk road's slip road, <c>*_link</c>) or "?" when not known.</summary>
        public static string Kind(bool? link) => link == null ? "?" : link.Value ? "link" : "mainline";

        public static string Line(int entity, float x, float z, string roadClass, bool? link, int routes, int cut) => string.Format(CultureInfo.InvariantCulture,
            "{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}\t{6}", entity, x, z, AuditTsv.Clean(roadClass), Kind(link), routes, cut);

        /// <summary>Routes along mainline and link segments (each segment's count added), and segments of each with routes.</summary>
        public (long mainline, long link, int mainlineSegments, int linkSegments) Totals(Func<int, bool?> link)
        {
            long main = 0, links = 0;
            int mainSegments = 0, linkSegments = 0;
            for (int s = 0; s < m_Routes.Length; s++)
            {
                if (m_Routes[s] == 0) continue;
                bool? l = link(s);
                if (l == true)
                {
                    links += m_Routes[s];
                    linkSegments++;
                }
                else if (l == false)
                {
                    main += m_Routes[s];
                    mainSegments++;
                }
            }

            return (main, links, mainSegments, linkSegments);
        }
    }

    /// <summary>The parts of a lane graph cut off from its largest, told as one line of summary.txt (#1240).</summary>
    public sealed class IslandTally
    {
        readonly SortedDictionary<string, int> m_Shapes = new SortedDictionary<string, int>(StringComparer.Ordinal);
        readonly List<int> m_Sizes = new List<int>();
        int m_DeadEnd, m_LaneEnds;

        public int Count => m_Sizes.Count;

        public void Add(string shape, int size, bool byDeadEnd)
        {
            m_Shapes.TryGetValue(shape, out int n);
            m_Shapes[shape] = n + 1;
            m_Sizes.Add(size);
            m_LaneEnds += size;
            if (byDeadEnd) m_DeadEnd++;
        }

        /// <summary>One line: how many parts, of what shapes, how many lane ends they hold, how many lie by a dead end, and the biggest few.</summary>
        public string Line(string mode, int biggest = 5)
        {
            var text = new StringBuilder();
            text.Append(string.Format(CultureInfo.InvariantCulture, "Lane islands, {0}: {1} parts off the largest, {2} lane ends in them, {3} by a dead end", mode, m_Sizes.Count, m_LaneEnds, m_DeadEnd));
            foreach (KeyValuePair<string, int> shape in m_Shapes) text.Append("; ").Append(shape.Value.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(shape.Key);
            if (m_Sizes.Count > 0)
            {
                List<int> top = m_Sizes.OrderByDescending(s => s).Take(biggest).ToList();
                text.Append("; the biggest ").Append(string.Join(", ", top.Select(s => s.ToString(CultureInfo.InvariantCulture)))).Append(" lane ends");
            }

            return text.ToString();
        }
    }

    /// <summary>
    /// Points on the map with a heading and a number (#1240): game lanes sampled along their length, OSM pieces sampled
    /// along theirs. Looked up by place and, when asked, by heading. Squares of a fixed size; a look-up reads the
    /// squares within reach in a fixed order, so the answer is the same every run.
    /// </summary>
    public sealed class AuditPointGrid
    {
        readonly float m_Cell;
        readonly Dictionary<long, List<int>> m_Squares = new Dictionary<long, List<int>>();
        readonly List<float> m_X = new List<float>(), m_Z = new List<float>(), m_Hx = new List<float>(), m_Hz = new List<float>();
        readonly List<int> m_Id = new List<int>();

        public AuditPointGrid(float cell = 20f)
        {
            m_Cell = Math.Max(0.5f, cell);
        }

        public int Count => m_Id.Count;

        static long Square(long x, long z) => (z << 32) ^ (x & 0xffffffffL);

        /// <summary>Adds a point at (x, z) heading (hx, hz) (any length; 0, 0 for none) for number <paramref name="id"/>.</summary>
        public void Add(float x, float z, float hx, float hz, int id)
        {
            double length = Math.Sqrt((double)hx * hx + (double)hz * hz);
            int p = m_Id.Count;
            m_X.Add(x);
            m_Z.Add(z);
            m_Hx.Add(length > 1e-6 ? (float)(hx / length) : 0f);
            m_Hz.Add(length > 1e-6 ? (float)(hz / length) : 0f);
            m_Id.Add(id);
            long key = Square((long)Math.Floor(x / m_Cell), (long)Math.Floor(z / m_Cell));
            if (!m_Squares.TryGetValue(key, out List<int> list)) m_Squares[key] = list = new List<int>(4);
            list.Add(p);
        }

        /// <summary>
        /// The numbers of the points within <paramref name="within"/> metres of (x, z), each once, in the order found. With a
        /// heading (hx, hz), only points heading within <paramref name="minDot"/> of it (the cosine of the angle between);
        /// <paramref name="minDot"/> below -1 takes every heading.
        /// </summary>
        public void Near(float x, float z, float within, List<int> ids, float hx = 0f, float hz = 0f, float minDot = -2f)
        {
            ids.Clear();
            double length = Math.Sqrt((double)hx * hx + (double)hz * hz);
            bool heading = minDot >= -1f && length > 1e-6;
            double ux = heading ? hx / length : 0, uz = heading ? hz / length : 0;
            int reach = Math.Max(1, (int)Math.Ceiling(within / m_Cell));
            long cx = (long)Math.Floor(x / m_Cell), cz = (long)Math.Floor(z / m_Cell);
            double limit = (double)within * within;
            for (long i = -reach; i <= reach; i++)
            {
                for (long j = -reach; j <= reach; j++)
                {
                    if (!m_Squares.TryGetValue(Square(cx + i, cz + j), out List<int> list)) continue;
                    foreach (int p in list)
                    {
                        double dx = m_X[p] - x, dz = m_Z[p] - z;
                        if (dx * dx + dz * dz > limit) continue;
                        if (heading && m_Hx[p] * ux + m_Hz[p] * uz < minDot) continue;
                        if (!ids.Contains(m_Id[p])) ids.Add(m_Id[p]);
                    }
                }
            }
        }

        /// <summary>The number of the nearest point within <paramref name="within"/> metres, -1 for none; the lower number among equals.</summary>
        public int Nearest(float x, float z, float within)
        {
            int reach = Math.Max(1, (int)Math.Ceiling(within / m_Cell));
            long cx = (long)Math.Floor(x / m_Cell), cz = (long)Math.Floor(z / m_Cell);
            double best = (double)within * within;
            int found = -1;
            for (long i = -reach; i <= reach; i++)
            {
                for (long j = -reach; j <= reach; j++)
                {
                    if (!m_Squares.TryGetValue(Square(cx + i, cz + j), out List<int> list)) continue;
                    foreach (int p in list)
                    {
                        double dx = m_X[p] - x, dz = m_Z[p] - z, d = dx * dx + dz * dz;
                        if (found < 0 ? d <= best : d < best || (d == best && m_Id[p] < found))
                        {
                            best = d;
                            found = m_Id[p];
                        }
                    }
                }
            }

            return found;
        }
    }
}
