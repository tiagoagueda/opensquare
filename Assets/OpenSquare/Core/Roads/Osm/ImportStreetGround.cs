using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Takes the humps roofs make out of the ground under ordinary streets (issue #1319). A real city's heights are a
    /// surface some 30 m coarse with its houses in it, so a street between houses goes up and down over their roofs:
    /// 60 % where the hill has 13 %. Motorways, trunk roads and railways are planned within their grade
    /// (<see cref="ImportHeightPlan"/>); an ordinary street may be as steep as its hill is, so here only a hump goes: a
    /// short rise and fall, both much steeper than the street runs before and after it. Under it the street runs on as it
    /// does on either side. A steep street, a hilltop, however sharp, a valley and a step keep their heights.
    /// </summary>
    public sealed class ImportStreetGround
    {
        /// <summary>Metres between the heights read along a street.</summary>
        public const double Step = 4.0;

        /// <summary>The longest hump taken out, metres: a block of houses, read through heights 30 m apart.</summary>
        public const double LongestHump = 110.0;

        /// <summary>The lowest one, metres.</summary>
        public const double LeastHump = 1.0;

        /// <summary>How much steeper than the street beside it both sides of a hump are, at least (12 percentage points).</summary>
        public const double SteeperBy = 0.12;

        /// <summary>The street before and after a hump is judged over this much of it, metres, or at least the lesser.</summary>
        public const double Beside = 40.0, LeastBeside = 12.0;

        /// <summary>Ground nearer than this to its cleaned height is left as it is, metres.</summary>
        public const double Tolerance = 0.25;

        /// <summary>A street's height changed at an end is eased out over this much of it, metres, or half of it.</summary>
        const double Easing = 30.0;

        /// <summary>Taking a roof out from under a junction may leave no street at it steeper than this, nor than it was.</summary>
        const double SteepestLeft = 0.15;

        /// <summary>The most humps taken out of one piece: a guard, not a rule.</summary>
        const int MostHumps = 12;

        /// <summary>A stretch of a street whose ground is set to these heights.</summary>
        public sealed class Cut
        {
            public OsmStreetPiece Piece;
            public double[] X, Z, Height;

            /// <summary>How far to each side of the street's line its ground is set, metres.</summary>
            public double HalfWidth;
        }

        /// <summary>The stretches to grade, in the order of their pieces.</summary>
        public readonly List<Cut> Cuts = new List<Cut>();

        /// <summary>Whether a piece is an ordinary street on the ground: not a railway, a motorway, a trunk road or a path, nor a bridge, a tunnel or lifted.</summary>
        public static bool Ordinary(OsmStreetPiece p) =>
            p?.Profile != null && p.Profile.Rail == null && !p.Bridge && !p.Tunnel && !p.Lifted && p.StartLevel == 0 && p.EndLevel == 0 &&
            p.Profile.Class != Lanes.RoadClass.Motorway && p.Profile.Class != Lanes.RoadClass.Trunk && p.Profile.Class != Lanes.RoadClass.Footway;

        /// <summary>One piece being worked on: its line with the street before and after it.</summary>
        sealed class Street
        {
            public OsmStreetPiece Piece;
            public double[] X, Z, S, Raw, Clean, Height;
            public int First, Last;   // of the piece itself
        }

        /// <summary>
        /// What to grade under a batch's ordinary streets. <paramref name="ground"/> is the height at a place
        /// (x, z), <paramref name="existing"/> that of a road node already built there, or null; NaN for one on a
        /// structure (a viaduct's end): a street meets it as it climbs or drops to it, and leaves the ground as it is (#1350).
        /// </summary>
        public static ImportStreetGround Make(IReadOnlyList<OsmStreetPiece> pieces, Func<double, double, double> ground, Func<double, double, double?> existing)
        {
            var result = new ImportStreetGround();
            var streets = new List<Street>();
            var fixedNodes = new HashSet<(int, int)>();
            foreach (OsmStreetPiece piece in pieces)
            {
                if (Ordinary(piece)) streets.Add(Read(piece, ground));
                else if (piece?.Profile != null && piece.Profile.Class != Lanes.RoadClass.Footway)
                {
                    // A bridge's, trunk road's or railway's end is the height plan's.
                    fixedNodes.Add(OsmStreetNetwork.NodeKey(piece.A));
                    fixedNodes.Add(OsmStreetNetwork.NodeKey(piece.D));
                }
            }

            // Each junction at the highest height a street running on through it has there; one at a street's end has no say.
            var nodes = new Dictionary<(int, int), double>();
            foreach (Street s in streets)
            {
                s.Clean = Clean(s.S, s.Raw, false, false, s.First, s.Last);
                if (s.First > 0) Vote(nodes, s.Piece.A, s.Clean[s.First]);
                if (s.Last < s.S.Length - 1) Vote(nodes, s.Piece.D, s.Clean[s.Last]);
            }

            // A junction lowered so far that a short street at it, kept up at its other end, would be steeper than it was goes back.
            var ends = new Dictionary<Street, (double, double)>();
            while (true)
            {
                var back = new HashSet<(int, int)>();
                foreach (Street s in streets)
                {
                    double start = NodeHeight(s.Piece.A, s.Raw[s.First]), end = NodeHeight(s.Piece.D, s.Raw[s.Last]);
                    if (ends.TryGetValue(s, out (double, double) was) && was == (start, end)) continue;
                    ends[s] = (start, end);
                    Shape(s, start, end);
                    if (Steepest(s, s.Height) <= Math.Max(SteepestLeft, Steepest(s, s.Raw)) + 0.02) continue;
                    if (Math.Abs(start - s.Raw[s.First]) > Tolerance) back.Add(OsmStreetNetwork.NodeKey(s.Piece.A));
                    if (Math.Abs(end - s.Raw[s.Last]) > Tolerance) back.Add(OsmStreetNetwork.NodeKey(s.Piece.D));
                    Ease(s, s.Raw, start, end);   // its hump reaches over a junction that stays up: it stays as well
                }

                int nodesBefore = nodes.Count;
                foreach ((int, int) key in back) nodes.Remove(key);
                if (nodes.Count == nodesBefore) break;
            }

            foreach (Street s in streets) result.Add(s);
            return result;

            double NodeHeight(Vector2 p, double raw)
            {
                if (existing?.Invoke(p.X, p.Y) is double built) return double.IsNaN(built) ? raw : built;
                (int, int) key = OsmStreetNetwork.NodeKey(p);
                return !fixedNodes.Contains(key) && nodes.TryGetValue(key, out double height) ? height : raw;
            }
        }

        static void Vote(Dictionary<(int, int), double> nodes, Vector2 at, double height)
        {
            (int, int) key = OsmStreetNetwork.NodeKey(at);
            if (!nodes.TryGetValue(key, out double other) || height > other) nodes[key] = height;
        }

        static Street Read(OsmStreetPiece piece, Func<double, double, double> ground)
        {
            var line = new List<Vector2>();
            if (piece.Before != null)
            {
                for (int i = piece.Before.Length - 1; i > 0; i--) line.Add(piece.Before[i]);
            }

            int firstPoint = line.Count;
            if (piece.Points != null && piece.Points.Length >= 2) line.AddRange(piece.Points);
            else line.AddRange(new[] { piece.A, piece.D });
            int lastPoint = line.Count - 1;
            if (piece.After != null)
            {
                for (int i = 1; i < piece.After.Length; i++) line.Add(piece.After[i]);
            }

            var x = new List<double>();
            var z = new List<double>();
            var s = new List<double>();
            var street = new Street { Piece = piece };
            double along = 0.0;
            for (int i = 0; i < line.Count; i++)
            {
                if (i > 0)
                {
                    double length = Vector2.Distance(line[i - 1], line[i]);
                    int parts = Math.Max(1, (int)Math.Ceiling(length / Step));
                    for (int k = 1; k <= parts; k++)
                    {
                        double t = (double)k / parts;
                        x.Add(line[i - 1].X + (line[i].X - line[i - 1].X) * t);
                        z.Add(line[i - 1].Y + (line[i].Y - line[i - 1].Y) * t);
                        s.Add(along + length * t);
                    }

                    along += length;
                }
                else
                {
                    x.Add(line[0].X);
                    z.Add(line[0].Y);
                    s.Add(0.0);
                }

                if (i == firstPoint) street.First = s.Count - 1;
                if (i == lastPoint) street.Last = s.Count - 1;
            }

            street.X = x.ToArray();
            street.Z = z.ToArray();
            street.S = s.ToArray();
            street.Raw = new double[street.S.Length];
            for (int i = 0; i < street.Raw.Length; i++) street.Raw[i] = ground(street.X[i], street.Z[i]);
            return street;
        }

        /// <summary>The steepest a piece is over some 12 m, at the heights <paramref name="h"/> along its street.</summary>
        static double Steepest(Street s, double[] h)
        {
            double most = 0.0, span = Math.Min(12.0, (s.S[s.Last] - s.S[s.First]) * 0.9);
            for (int i = s.First, j = i; i < s.Last; i++)
            {
                while (j < s.Last && s.S[j] - s.S[i] < span) j++;
                if (s.S[j] - s.S[i] < span) break;
                most = Math.Max(most, Math.Abs(h[j] - h[i]) / Math.Max(0.1, s.S[j] - s.S[i]));
            }

            return most;
        }

        /// <summary>A piece's heights with its ends at their junctions'.</summary>
        static void Shape(Street s, double start, double end)
        {
            // A junction that is not where its street has it (lowered from under a roof the street ends at, or kept up)
            // is where the street starts from: the foot of a hump, or no hump at all.
            double[] clean = s.Clean;
            bool startsThere = Math.Abs(start - clean[s.First]) > Tolerance, endsThere = Math.Abs(end - clean[s.Last]) > Tolerance;
            if (startsThere || endsThere)
            {
                int from = startsThere ? s.First : 0, n = (endsThere ? s.Last + 1 : s.S.Length) - from;
                double[] along = new double[n], raw = new double[n];
                Array.Copy(s.S, from, along, 0, n);
                Array.Copy(s.Raw, from, raw, 0, n);
                if (startsThere) raw[0] = start;
                if (endsThere) raw[n - 1] = end;
                clean = (double[])s.Raw.Clone();
                Array.Copy(Clean(along, raw, startsThere, endsThere, s.First - from, s.Last - from), 0, clean, from, n);
            }

            Ease(s, clean, start, end);
        }

        /// <summary>Sets a piece to the heights <paramref name="clean"/>, eased to its ends' own.</summary>
        static void Ease(Street s, double[] clean, double start, double end)
        {
            double length = s.S[s.Last] - s.S[s.First], ease = Math.Max(0.1, Math.Min(Easing, length * 0.5));
            double atStart = start - clean[s.First], atEnd = end - clean[s.Last];
            s.Height = (double[])clean.Clone();
            for (int i = s.First; i <= s.Last; i++)
            {
                double from = s.S[i] - s.S[s.First], to = length - from;
                s.Height[i] = clean[i] + atStart * Math.Max(0.0, 1.0 - from / ease) + atEnd * Math.Max(0.0, 1.0 - to / ease);
            }
        }

        /// <summary>The stretches of a piece that change.</summary>
        void Add(Street s)
        {
            int n = s.Last - s.First + 1;
            var moved = new bool[n];
            for (int i = 0; i < n; i++) moved[i] = Math.Abs(s.Height[s.First + i] - s.Raw[s.First + i]) > Tolerance;

            double half = Math.Max(3.0, Math.Min(12.0, s.Piece.Profile.TotalWidth * 0.5 + 1.0));
            for (int i = 0; i < n; i++)
            {
                if (!moved[i]) continue;
                int j = i;
                while (j + 1 < n && (moved[j + 1] || j + 2 < n && moved[j + 2])) j++;
                int a = Math.Max(0, i - 1), b = Math.Min(n - 1, j + 1);
                var cut = new Cut { Piece = s.Piece, HalfWidth = half, X = new double[b - a + 1], Z = new double[b - a + 1], Height = new double[b - a + 1] };
                for (int k = a; k <= b; k++)
                {
                    cut.X[k - a] = s.X[s.First + k];
                    cut.Z[k - a] = s.Z[s.First + k];
                    cut.Height[k - a] = s.Height[s.First + k];
                }

                Cuts.Add(cut);
                i = j + 1;
            }
        }

        /// <summary>
        /// The heights <paramref name="raw"/> at the distances <paramref name="s"/> along a street with the roofs' humps
        /// taken out. A street's end is never a hump's foot, unless its height is known
        /// (<paramref name="startKnown"/>, <paramref name="endKnown"/>). Only humps that reach into
        /// <paramref name="first"/> to <paramref name="last"/> are looked for.
        /// </summary>
        public static double[] Clean(double[] s, double[] raw, bool startKnown = false, bool endKnown = false, int first = 0, int last = int.MaxValue)
        {
            var h = (double[])raw.Clone();
            int n = h.Length;
            last = Math.Min(last, n - 1);
            // How the street runs up to each place from before it, and on from each place after it.
            var before = new double[n];
            var after = new double[n];
            var slopes = new List<double>();
            for (int i = 0; i < n; i++)
            {
                before[i] = Slope(s, h, i, -1, slopes);
                after[i] = Slope(s, h, i, 1, slopes);
            }

            for (int hump = 0; hump < MostHumps; hump++)
            {

                double most = 0.0;
                int from = -1, to = -1;
                var falls = new bool[n];
                for (int b = Math.Max(2, first + 1); b < n; b++) falls[b] = double.IsNaN(after[b]) ? endKnown && b == n - 1 : Rises(s, h, b, -1, -after[b]);
                for (int a = 0; a < n - 2 && a < last; a++)
                {
                    if (double.IsNaN(before[a]) ? !(startKnown && a == 0) : !Rises(s, h, a, 1, before[a])) continue;
                    for (int b = a + 2; b < n && s[b] - s[a] <= LongestHump; b++)
                    {
                        if (b <= first || !falls[b]) continue;
                        double size = Hump(s, h, a, b, before[a], after[b]);
                        if (size > most + 1e-6)
                        {
                            most = size;
                            from = a;
                            to = b;
                        }
                    }
                }

                if (from < 0) break;
                for (int i = from + 1; i < to; i++) h[i] = Math.Min(h[i], Under(s, h, from, to, before[from], after[to], s[i]));
                for (int i = 0; i < n; i++)
                {
                    if (s[i] >= s[from] && s[i] <= s[to] + Beside) before[i] = Slope(s, h, i, -1, slopes);
                    if (s[i] <= s[to] && s[i] >= s[from] - Beside) after[i] = Slope(s, h, i, 1, slopes);
                }
            }

            return h;
        }

        /// <summary>
        /// The height a street has at <paramref name="at"/> without what stands on it between a and b: as it runs up to a
        /// and on from b, whichever is lower, so a hilltop between them stays, and never under the straight line from a to
        /// b, so a valley is not dug deeper.
        /// </summary>
        static double Under(double[] s, double[] h, int a, int b, double before, double after, double at)
        {
            double ha = h[a], hb = h[b];
            double chord = ha + (hb - ha) * (at - s[a]) / (s[b] - s[a]);
            double left = double.IsNaN(before) ? chord : ha + before * (at - s[a]);
            double right = double.IsNaN(after) ? chord : hb - after * (s[b] - at);
            return Math.Max(chord, Math.Min(left, right));
        }

        /// <summary>Whether the street climbs from a place, one way along it, as steeply as a hump's side does: a quick look before a hump is measured.</summary>
        static bool Rises(double[] s, double[] h, int at, int way, double slope)
        {
            for (int i = at + way; i >= 0 && i < s.Length && Math.Abs(s[i] - s[at]) < LongestHump; i += way)
            {
                if (h[i] - h[at] >= (slope + SteeperBy) * Math.Abs(s[i] - s[at])) return true;
            }

            return false;
        }

        /// <summary>The size of the hump between a and b, square metres of its side view; 0 when what stands there is none.</summary>
        static double Hump(double[] s, double[] h, int a, int b, double before, double after)
        {
            double area = 0.0, highest = 0.0;
            int top = -1;
            for (int i = a + 1; i < b; i++)
            {
                double over = h[i] - Under(s, h, a, b, before, after, s[i]);
                if (over > highest)
                {
                    highest = over;
                    top = i;
                }

                area += Math.Max(0.0, over) * (s[i + 1] - s[i - 1]) * 0.5;
            }

            if (highest < LeastHump) return 0.0;
            double chord = (h[b] - h[a]) / (s[b] - s[a]);
            double up = (h[top] - h[a]) / (s[top] - s[a]), down = (h[b] - h[top]) / (s[b] - s[top]);
            if (up < (double.IsNaN(before) ? chord : before) + SteeperBy || down > (double.IsNaN(after) ? chord : after) - SteeperBy) return 0.0;
            return area;
        }

        /// <summary>
        /// The slope of the street on one side of a place (the middle one of the slopes between its heights there, so a
        /// single odd height does not turn it), uphill along the line positive; NaN when too little street is there.
        /// </summary>
        static double Slope(double[] s, double[] h, int at, int way, List<double> slopes)
        {
            int far = at;
            while (far + way >= 0 && far + way < s.Length && Math.Abs(s[far + way] - s[at]) <= Beside) far += way;
            if (Math.Abs(s[far] - s[at]) < LeastBeside) return double.NaN;
            int lo = Math.Min(at, far), hi = Math.Max(at, far);
            slopes.Clear();
            for (int i = lo; i <= hi; i++)
            {
                for (int j = i + 1; j <= hi; j++)
                {
                    if (s[j] - s[i] > 1e-3) slopes.Add((h[j] - h[i]) / (s[j] - s[i]));
                }
            }

            slopes.Sort();
            int m = slopes.Count / 2;
            return slopes.Count % 2 == 1 ? slopes[m] : (slopes[m - 1] + slopes[m]) * 0.5;
        }
    }
}
