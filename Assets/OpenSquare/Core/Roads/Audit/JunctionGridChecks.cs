using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// One line or pipe of a junction grid cell's network (#1129): which arm it belongs to, the network nodes at its
    /// two ends (lines whose ends have the same key join there, as the utility graphs join them), and for a gravity
    /// pipe the ground at each end, its diameter and its length.
    /// </summary>
    public struct JoinLink
    {
        public int Arm;
        public long A, B;
        public long GroundAMm, GroundBMm;
        public int DiameterMm;
        public long LengthM;

        public JoinLink(int arm, long a, long b, long groundAMm = 0, long groundBMm = 0, int diameterMm = 0, long lengthM = 1)
        {
            Arm = arm;
            A = a;
            B = b;
            GroundAMm = groundAMm;
            GroundBMm = groundBMm;
            DiameterMm = diameterMm;
            LengthM = lengthM;
        }
    }

    /// <summary>The network parts a cell's arms make (#1129).</summary>
    public sealed class JoinReport
    {
        /// <summary>Parts among the arms that have a line: 1 when they all join through the node, 0 when none has one.</summary>
        public int Parts;

        /// <summary>Each arm's part, numbered from 0 in arm order; -1 for an arm with no line.</summary>
        public int[] PartOfArm;

        /// <summary>Arms with no line at all.</summary>
        public int Missing;
    }

    /// <summary>
    /// The junction test grid's checks that need no world (#1129): whether a cell's lines are one network through the
    /// node, whether its sewers and drains fall to an outlet (the drainage solver's own rules), the grades it tilts
    /// the ground to, and the least angles a kind was built at and refused at.
    /// </summary>
    public static class JunctionGridChecks
    {
        /// <summary>
        /// The parts <paramref name="links"/> make, joined wherever two of them share a node key; an arm of several
        /// links is one part with itself only where its links join.
        /// </summary>
        public static JoinReport Parts(IReadOnlyList<JoinLink> links, int arms)
        {
            var parent = new Dictionary<long, long>();
            long Find(long x)
            {
                if (!parent.TryGetValue(x, out long p))
                {
                    parent[x] = x;
                    return x;
                }

                if (p == x) return x;
                long root = Find(p);
                parent[x] = root;
                return root;
            }

            foreach (JoinLink l in links)
            {
                long a = Find(l.A), b = Find(l.B);
                if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
            }

            var report = new JoinReport { PartOfArm = new int[arms] };
            var number = new Dictionary<long, int>();
            for (int arm = 0; arm < arms; arm++)
            {
                report.PartOfArm[arm] = -1;
                foreach (JoinLink l in links)
                {
                    if (l.Arm != arm) continue;
                    long root = Find(l.A);
                    if (!number.TryGetValue(root, out int part)) number[root] = part = number.Count;
                    report.PartOfArm[arm] = part;
                    break;
                }

                if (report.PartOfArm[arm] < 0) report.Missing++;
            }

            report.Parts = number.Count;
            return report;
        }

        /// <summary>
        /// Why the arms are not one part, or "" when they are: each arm that is not in the first arm's part, with
        /// <paramref name="note"/>'s words on it (where its end at the node is, what it is rated), and, when
        /// <paramref name="countMissing"/>, each arm with no line (a road arm that does not carry the supplement).
        /// </summary>
        public static string WhyApart(JoinReport report, bool countMissing, Func<int, string> note = null)
        {
            var why = new List<string>();
            int first = Array.FindIndex(report.PartOfArm, p => p >= 0);
            for (int arm = 0; arm < report.PartOfArm.Length; arm++)
            {
                int part = report.PartOfArm[arm];
                string words = note?.Invoke(arm);
                string tail = string.IsNullOrEmpty(words) ? "" : " (" + words + ")";
                if (part < 0)
                {
                    if (countMissing) why.Add($"arm {arm + 1} has none{tail}");
                }
                else if (part != report.PartOfArm[first])
                {
                    why.Add($"arm {arm + 1} not joined to arm {first + 1}{tail}");
                }
            }

            return string.Join("; ", why);
        }

        /// <summary>How far from level a cell's end may lie and still count as level, millimetres.</summary>
        const long LevelMm = 10;

        /// <summary>
        /// Whether a gravity network (sewers, storm drains) drains, by the drainage solver's own rules (least fall,
        /// how deep a chain may go, <see cref="DrainageSolver"/>): every arm end lower than the node
        /// (<paramref name="nodeGroundMm"/>) is an outfall, or the lowest end when none is; a little water comes in at
        /// every other end and at the node, and must reach one. False, with <paramref name="why"/>, for what does not.
        /// </summary>
        public static bool Falls(IReadOnlyList<JoinLink> links, long nodeGroundMm, out string why)
        {
            why = "";
            if (links.Count == 0) return true;
            var graph = new DrainageGraph(UtilityKind.Sewage);
            var node = new Dictionary<long, int>();
            var arm = new Dictionary<int, int>();
            var degree = new List<int>();
            int NodeOf(long key, long ground)
            {
                if (node.TryGetValue(key, out int n)) return n;
                n = graph.AddNode(ground);
                node[key] = n;
                degree.Add(0);
                return n;
            }

            foreach (JoinLink l in links)
            {
                int a = NodeOf(l.A, l.GroundAMm), b = NodeOf(l.B, l.GroundBMm);
                // Plenty of room: the check is of the fall, not of the size.
                graph.AddPipe(a, b, Math.Max(100, l.DiameterMm), 1_000_000, Math.Max(1, l.LengthM));
                degree[a]++;
                degree[b]++;
                if (!arm.ContainsKey(a)) arm[a] = l.Arm;
                if (!arm.ContainsKey(b)) arm[b] = l.Arm;
            }

            int count = graph.Nodes.Count;
            var ends = Enumerable.Range(0, count).Where(n => degree[n] == 1).ToList();
            var outlets = new HashSet<int>(ends.Where(n => graph.Nodes[n].GroundMm < nodeGroundMm - LevelMm));
            if (outlets.Count == 0 && ends.Count > 0)
            {
                long lowest = ends.Min(n => graph.Nodes[n].GroundMm);
                outlets.Add(ends.First(n => graph.Nodes[n].GroundMm == lowest));
            }

            foreach (int o in outlets) graph.AddOutlet(o, DrainOutletKind.Outfall, 0);
            var inflowAt = new List<int>();
            for (int n = 0; n < count; n++)
            {
                if (outlets.Contains(n)) continue;
                graph.AddInflow(n, 1_000);
                inflowAt.Add(n);
            }

            DrainageResult result = DrainageSolver.Solve(graph);
            var bad = new List<string>();
            for (int i = 0; i < inflowAt.Count; i++)
            {
                if (result.Inflow[i] == DrainService.Ok) continue;
                int n = inflowAt[i];
                double rise = (nodeGroundMm - graph.Nodes[n].GroundMm) / 1000.0;
                string what = result.Inflow[i] == DrainService.NoOutlet ? "has no way down to an outfall" : "backs up";
                bad.Add(degree[n] == 1
                    ? string.Format(CultureInfo.InvariantCulture, "arm {0}'s end {1} ({2:0.0} m {3} the node)", arm[n] + 1, what, Math.Abs(rise), rise >= 0 ? "below" : "above")
                    : "the node " + what);
            }

            if (outlets.Count == 0) bad.Add("no end to let out at");
            why = string.Join("; ", bad);
            return bad.Count == 0;
        }

        /// <summary>The steepest grade <c>-osjunctiontilt</c> takes, percent.</summary>
        public const int MaxGrade = 30;

        /// <summary>
        /// Reads <c>-osjunctiontilt</c>: grades in percent split by commas, each 0 to <see cref="MaxGrade"/>, in the
        /// order given, each once. Empty or null is level ground only. Null, with <paramref name="why"/>, for
        /// anything else.
        /// </summary>
        public static List<int> ParseGrades(string text, out string why)
        {
            why = null;
            var grades = new List<int>();
            if (string.IsNullOrWhiteSpace(text))
            {
                grades.Add(0);
                return grades;
            }

            foreach (string part in text.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0))
            {
                if (!int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) || g < 0 || g > MaxGrade)
                {
                    why = $"cannot read the grade {part}: whole percent from 0 to {MaxGrade}, split by commas (0,3,6,9,12,15)";
                    return null;
                }

                if (!grades.Contains(g)) grades.Add(g);
            }

            if (grades.Count == 0) grades.Add(0);
            return grades;
        }

        /// <summary>
        /// The height of tilted ground <paramref name="dx"/> metres along +x from a cell's centre at
        /// <paramref name="centreY"/>: it falls <paramref name="gradePercent"/> % towards +x.
        /// </summary>
        public static float PlaneHeight(float centreY, float dx, int gradePercent) => centreY - dx * gradePercent / 100f;

        /// <summary>
        /// How far apart the centres of two tilted cells must stand, metres, so neither cell's slope reaches the
        /// other's arms: the slope runs <paramref name="half"/> either side of the centre along x and is flat
        /// <paramref name="half"/> across. The terraformer grades by the distance to the line between the slope's ends,
        /// so past each end along x the flat strip goes on as a round cap <paramref name="half"/> wide at that end's
        /// height, then its cutting or embankment (<paramref name="bank"/>). Along x that is twice
        /// <paramref name="half"/> and the bank; across, <paramref name="half"/> and the bank. 40 m spare between.
        /// </summary>
        public static float TiltSpacing(float half, float bank, bool alongX) => 2f * ((alongX ? 2f : 1f) * half + bank) + 40f;

        /// <summary>
        /// Where a block of <paramref name="cells"/> cells starts, from the free cell at <paramref name="row"/>,
        /// <paramref name="column"/>, which it moves past the block. <paramref name="shared"/>: a block goes on in the row
        /// of the one before while it fits there whole; otherwise every block starts a row and wraps onto the next ones.
        /// </summary>
        public static void Place(int cells, int columns, bool shared, ref int row, ref int column, out int firstRow, out int firstColumn)
        {
            if (column > 0 && (!shared || column + cells > columns))
            {
                row++;
                column = 0;
            }

            firstRow = row;
            firstColumn = column;
            int end = column + Math.Max(0, cells);
            row += end / columns;
            column = end % columns;
        }

        /// <summary>
        /// The place nearest (<paramref name="x"/>, <paramref name="z"/>), no further than the two rooms along x and z, where a cell's
        /// arms lie dry: from the centre along each of the <paramref name="ways"/> for <paramref name="reach"/> metres and
        /// <paramref name="side"/> to each side, looked at every <paramref name="step"/>. False, and the place itself, where there is none.
        /// </summary>
        public static bool DryPlace(float x, float z, float roomX, float roomZ, IReadOnlyList<(float x, float z)> ways, float reach, float side, float step,
            Func<float, float, bool> wet, out float dryX, out float dryZ)
        {
            const float Move = 40f;

            bool Dry(float cx, float cz)
            {
                foreach ((float wx, float wz) in ways)
                {
                    for (float along = 0f; along <= reach; along += step)
                    {
                        for (float off = -side; off <= side; off += step)
                        {
                            if (wet(cx + wx * along - wz * off, cz + wz * along + wx * off)) return false;
                        }
                    }
                }

                return true;
            }

            int nx = (int)(Math.Max(0f, roomX) / Move), nz = (int)(Math.Max(0f, roomZ) / Move);
            var places = new List<(int i, int j)>();
            for (int i = -nx; i <= nx; i++)
            {
                for (int j = -nz; j <= nz; j++) places.Add((i, j));
            }

            places.Sort((a, b) =>
            {
                int near = (a.i * a.i + a.j * a.j).CompareTo(b.i * b.i + b.j * b.j);
                return near != 0 ? near : a.CompareTo(b);
            });
            foreach ((int i, int j) in places)
            {
                dryX = x + i * Move;
                dryZ = z + j * Move;
                if (Dry(dryX, dryZ)) return true;
            }

            dryX = x;
            dryZ = z;
            return false;
        }

        /// <summary>How many rows blocks of these many cells take, placed one after the other by <see cref="Place"/>.</summary>
        public static int Rows(IEnumerable<int> blocks, int columns, bool shared)
        {
            int row = 0, column = 0;
            foreach (int cells in blocks) Place(cells, columns, shared, ref row, ref column, out _, out _);
            return column > 0 ? row + 1 : row;
        }

        /// <summary>
        /// A kind's least angle: of the cells built whole (<c>ok</c>), the least angle between two arms of any; of
        /// the others, the greatest such angle (where refusals stop). -1 for none of either.
        /// </summary>
        public static (int leastBuilt, int mostRefused) Angles(IEnumerable<(int[] gaps, bool ok)> cells)
        {
            int built = -1, refused = -1;
            foreach ((int[] gaps, bool ok) in cells)
            {
                if (gaps == null || gaps.Length == 0) continue;
                int least = gaps.Min();
                if (ok) built = built < 0 ? least : Math.Min(built, least);
                else refused = Math.Max(refused, least);
            }

            return (built, refused);
        }

        // ---------- Tram corners (#1257) ----------

        /// <summary>A tram turn through a node counts as a corner from this many degrees; below it the track runs on.</summary>
        public const float TramCornerDegrees = 10f;

        /// <summary>The kinds <c>tramcorners</c> stands for (#1257): every street and track with tram track, and the tram street in Lisbon's 900 mm gauge.</summary>
        public static readonly string[] TramCornerKinds =
        {
            "core.tram-street", "core.tram-street+gauge:900", "core.tram-avenue", "core.tram-track", "core.tram-track-ballast",
            "core.local-street+TramTracks:Setts",
        };

        /// <summary>The sides <c>thirdrail@&lt;kind&gt;</c> lays the conductor rail on (#1177): away-from-platform is outer where no platform is, as in the grid.</summary>
        public static readonly ThirdRailPlacement[] GridThirdRailSides = { ThirdRailPlacement.Outer, ThirdRailPlacement.Inner, ThirdRailPlacement.Left, ThirdRailPlacement.Right };

        /// <summary>The contacts <c>thirdrail@&lt;kind&gt;</c> gives each side (#1177).</summary>
        public static readonly ThirdRailContact[] GridThirdRailContacts = { ThirdRailContact.Top, ThirdRailContact.Side, ThirdRailContact.Bottom };

        /// <summary>
        /// What <c>thirdrail@&lt;kind&gt;</c> stands for (#1177): the third-rail kind with its conductor rail on each side
        /// and each contact, <c>&lt;kind&gt;+thirdrail:&lt;side&gt;:&lt;contact&gt;</c>, sides first.
        /// </summary>
        public static List<string> ThirdRailKinds(string kind)
        {
            var kinds = new List<string>();
            foreach (ThirdRailPlacement side in GridThirdRailSides)
            {
                foreach (ThirdRailContact contact in GridThirdRailContacts)
                {
                    kinds.Add(kind + "+thirdrail:" + ThirdRailLayout.SideWord(side) + ":" + ThirdRailLayout.ContactWord(contact));
                }
            }

            return kinds;
        }

        /// <summary>
        /// A kind's <c>thirdrail:&lt;side&gt;[:&lt;contact&gt;]</c> part (#1177), as in
        /// <c>core.rail.metro-double-third-rail-750v-dc-standard+thirdrail:inner:side</c>: the stretch's conductor rail
        /// as the track picker would choose it (side by its word, <c>outer</c>, <c>inner</c>, <c>left</c>, <c>right</c>
        /// or <c>away-from-platform</c>; contact <c>top</c>, <c>side</c> or <c>bottom</c>, the kind's own when left
        /// out). False when the part is not one; <paramref name="why"/> says what is wrong with one that is.
        /// </summary>
        public static bool TryParseThirdRail(string part, out ThirdRailPlacement side, out ThirdRailContact? contact, out string why)
        {
            side = ThirdRailPlacement.Outer;
            contact = null;
            why = null;
            const string mark = "thirdrail:";
            if (part == null || !part.StartsWith(mark, StringComparison.Ordinal)) return false;
            string[] words = part.Substring(mark.Length).Split(':');
            if (words.Length > 2 || !ThirdRailLayout.TryParseSide(words[0], out side))
            {
                why = "a third rail is thirdrail:<outer|inner|left|right|away-from-platform>[:<top|side|bottom>]: " + part;
                return true;
            }

            if (words.Length == 2)
            {
                if (!ThirdRailLayout.TryParseContact(words[1], out ThirdRailContact c))
                {
                    why = "a third rail's contact is top, side or bottom: " + part;
                    return true;
                }

                contact = c;
            }

            return true;
        }

        /// <summary>
        /// A kind's <c>gauge:&lt;mm&gt;</c> part (#1257), as in <c>core.tram-street+gauge:900</c>: the gauge its tram
        /// track is laid to. False when the part is not a gauge; <paramref name="why"/> says what is wrong with one that
        /// is (not a number, or not between 500 and 2000 mm); 0 is a central guide rail (#1307).
        /// </summary>
        public static bool TryParseGauge(string part, out int gaugeMm, out string why)
        {
            gaugeMm = TrackGauges.Unset;
            why = null;
            const string mark = "gauge:";
            if (part == null || !part.StartsWith(mark, StringComparison.Ordinal)) return false;
            if (!int.TryParse(part.Substring(mark.Length), NumberStyles.None, CultureInfo.InvariantCulture, out gaugeMm)
                || (!CentralRail.Is(gaugeMm) && (gaugeMm < 500 || gaugeMm > 2000)))
            {
                why = "a gauge is millimetres from 500 to 2000, or 0 for a central guide rail: " + part;
                gaugeMm = TrackGauges.Unset;
            }

            return true;
        }

        /// <summary>
        /// A tram kind's corners over its cells (#1257): the least radius of a tram turn in any cell (infinity when no
        /// cell has one), how many cells have a tram turn, and how many of those turn tighter than
        /// <paramref name="allowed"/> metres, the least radius the rules allow the track. A cell's radius is
        /// infinity when its tram does not turn there.
        /// </summary>
        public static (float least, int cornered, int tighter) TramCorners(IEnumerable<float> cellRadii, float allowed)
        {
            float least = float.PositiveInfinity;
            int cornered = 0, tighter = 0;
            foreach (float r in cellRadii)
            {
                if (float.IsInfinity(r) || float.IsNaN(r)) continue;
                cornered++;
                least = Math.Min(least, r);
                if (r < allowed) tighter++;
            }

            return (least, cornered, tighter);
        }
    }
}
