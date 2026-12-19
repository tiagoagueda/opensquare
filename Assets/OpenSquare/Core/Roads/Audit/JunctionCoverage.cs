using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>One arm of a junction the audit's junction pass checks (#1188): a road end, with the car lanes on it.</summary>
    public struct JunctionArm
    {
        /// <summary>Car lanes on this arm arriving at the junction, and leaving it.</summary>
        public int LanesIn, LanesOut;

        /// <summary>The road class, as a number, for telling a change of class at a two-arm node.</summary>
        public int Class;

        /// <summary>A slip road (an imported <c>*_link</c> way, <c>CrossSection.Link</c>; #1250).</summary>
        public bool Link;

        public JunctionArm(int lanesIn, int lanesOut, int roadClass = 0, bool link = false)
        {
            LanesIn = lanesIn;
            LanesOut = lanesOut;
            Class = roadClass;
            Link = link;
        }

        public bool CarriesCars => LanesIn + LanesOut > 0;
    }

    /// <summary>A car turn through a junction: from a lane of one arm to a lane of another, with its path on the plan.</summary>
    public struct JunctionTurn
    {
        public int FromArm, ToArm;

        /// <summary>The lanes it joins, as the caller numbers them.</summary>
        public int FromLane, ToLane;

        /// <summary>Points of its path on the plan, x and z in turn (x0, z0, x1, z1, ...); null when not known.</summary>
        public float[] Path;

        public JunctionTurn(int fromArm, int toArm, int fromLane, int toLane, float[] path = null)
        {
            FromArm = fromArm;
            ToArm = toArm;
            FromLane = fromLane;
            ToLane = toLane;
            Path = path;
        }

        public bool IsUTurn => FromArm == ToArm;
    }

    /// <summary>A finding of the junction pass: its kind (<c>junction-...</c>), how bad, and what it says.</summary>
    public struct JunctionFinding
    {
        public string Kind;
        public AuditSeverity Severity;
        public string Detail;

        public JunctionFinding(string kind, AuditSeverity severity, string detail)
        {
            Kind = kind;
            Severity = severity;
            Detail = detail;
        }
    }

    /// <summary>
    /// Which ways a car may go through one junction (#1188): for each arm with lanes coming in, the arms it
    /// can leave by. Flags an arm cars come in by and cannot leave, an arm cars may leave by that no other arm
    /// reaches, a junction whose arms are all in or all out, an arm whose only way on is a U-turn, and two
    /// lanes of one approach whose turns cross each other's paths. Plain C#, tested without Unity.
    /// </summary>
    public sealed class JunctionCoverage
    {
        public const string InNoWayOut = "junction-in-no-way-out";
        public const string OutUnreached = "junction-out-unreached";
        public const string AllIn = "junction-all-in";
        public const string AllOut = "junction-all-out";
        public const string UTurnOnly = "junction-uturn-only";
        public const string TurnsCross = "junction-turns-cross";

        /// <summary>Not a fault: a motorway's diverge or merge, drawn as a fork piece with no plate (#1250, <see cref="IsMotorwayFork"/>).</summary>
        public const string ForkPiece = "junction-fork-piece";

        /// <summary>For each arm, the arms its cars can leave by, in order; empty for an arm no car comes in by.</summary>
        public readonly List<int>[] Exits;

        public readonly List<JunctionFinding> Findings = new List<JunctionFinding>();

        readonly IReadOnlyList<JunctionArm> m_Arms;

        JunctionCoverage(IReadOnlyList<JunctionArm> arms)
        {
            m_Arms = arms;
            Exits = new List<int>[arms.Count];
            for (int i = 0; i < arms.Count; i++) Exits[i] = new List<int>();
        }

        /// <summary>
        /// Whether the pass checks a node: three or more arms carrying cars (a motorway's merge and diverge
        /// are three-arm nodes), or two where the road's class or its number of car lanes changes.
        /// </summary>
        public static bool IsJunction(IReadOnlyList<JunctionArm> arms)
        {
            int cars = 0, first = -1, second = -1;
            for (int i = 0; i < arms.Count; i++)
            {
                if (!arms[i].CarriesCars) continue;
                cars++;
                if (first < 0) first = i;
                else if (second < 0) second = i;
            }

            if (cars >= 3) return true;
            if (cars != 2) return false;
            JunctionArm a = arms[first], b = arms[second];
            return a.Class != b.Class || a.LanesIn + a.LanesOut != b.LanesIn + b.LanesOut;
        }

        /// <summary>Works out the ways through a junction and what is wrong with them.</summary>
        public static JunctionCoverage Check(IReadOnlyList<JunctionArm> arms, IReadOnlyList<JunctionTurn> turns)
        {
            var c = new JunctionCoverage(arms);
            var reached = new bool[arms.Count];
            foreach (JunctionTurn t in turns)
            {
                if (t.FromArm < 0 || t.FromArm >= arms.Count || t.ToArm < 0 || t.ToArm >= arms.Count) continue;
                if (!c.Exits[t.FromArm].Contains(t.ToArm)) c.Exits[t.FromArm].Add(t.ToArm);
                if (!t.IsUTurn) reached[t.ToArm] = true;
            }

            foreach (List<int> exits in c.Exits) exits.Sort();

            bool anyIn = false, anyOut = false;
            int carArms = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArm arm = arms[i];
                if (!arm.CarriesCars) continue;
                carArms++;
                anyIn |= arm.LanesIn > 0;
                anyOut |= arm.LanesOut > 0;
                if (arm.LanesIn > 0 && c.Exits[i].Count == 0)
                {
                    c.Findings.Add(new JunctionFinding(InNoWayOut, AuditSeverity.Error, $"arm {i}: {arm.LanesIn} lanes come in, no turn leaves"));
                }
                else if (arm.LanesIn > 0 && c.Exits[i].Count == 1 && c.Exits[i][0] == i)
                {
                    c.Findings.Add(new JunctionFinding(UTurnOnly, AuditSeverity.Warning, $"arm {i}: the only way on is a U-turn"));
                }

                if (arm.LanesOut > 0 && !reached[i])
                {
                    c.Findings.Add(new JunctionFinding(OutUnreached, AuditSeverity.Error, $"arm {i}: {arm.LanesOut} lanes go out, no other arm turns into them"));
                }
            }

            if (carArms >= 2 && anyIn && !anyOut) c.Findings.Add(new JunctionFinding(AllIn, AuditSeverity.Error, $"all {carArms} arms one way in"));
            if (carArms >= 2 && anyOut && !anyIn) c.Findings.Add(new JunctionFinding(AllOut, AuditSeverity.Error, $"all {carArms} arms one way out"));

            int crossings = 0;
            string first = null;
            for (int i = 0; i < turns.Count; i++)
            {
                for (int j = i + 1; j < turns.Count; j++)
                {
                    if (!CrossWithinApproach(turns[i], turns[j])) continue;
                    crossings++;
                    first ??= $"lanes {turns[i].FromLane} > {turns[i].ToLane} and {turns[j].FromLane} > {turns[j].ToLane} of arm {turns[i].FromArm}";
                }
            }

            if (crossings > 0)
            {
                c.Findings.Add(new JunctionFinding(TurnsCross, AuditSeverity.Warning, $"{crossings} pairs of turns from one approach cross, first {first}"));
            }

            return c;
        }

        /// <summary>
        /// Whether two turns from different lanes of one arm, into different lanes, cross on the plan:
        /// side by side lanes should keep side by side through the junction. Turns sharing a lane meet at its
        /// end, as they must; turns from different arms cross where the junction controls them.
        /// </summary>
        public static bool CrossWithinApproach(in JunctionTurn a, in JunctionTurn b)
        {
            if (a.FromArm != b.FromArm || a.FromLane == b.FromLane || a.ToLane == b.ToLane) return false;
            if (a.Path == null || b.Path == null || a.Path.Length < 4 || b.Path.Length < 4) return false;
            // By lane order (#1216): only lanes that swap sides cross. Lanes that split many to many (3 lanes into
            // 2 + 2) keep their order though their curves may touch on the way.
            if (!SwapSides(a.Path, b.Path)) return false;
            for (int i = 0; i + 3 < a.Path.Length; i += 2)
            {
                for (int j = 0; j + 3 < b.Path.Length; j += 2)
                {
                    if (SegmentsCross(a.Path[i], a.Path[i + 1], a.Path[i + 2], a.Path[i + 3], b.Path[j], b.Path[j + 1], b.Path[j + 2], b.Path[j + 3])) return true;
                }
            }

            return false;
        }

        /// <summary>Lanes nearer each other than this across the way, metres, are side by side in no order.</summary>
        const double SideBySide = 0.3;

        /// <summary>
        /// Whether two turns from one approach swap sides (#1216): lane i left of lane j where they start, but i's end right
        /// of j's. Left and right are across the way they come in (the mean of their first steps' directions), so a turn
        /// into another arm has its end measured the same way. False when either pair of ends is side by side.
        /// </summary>
        public static bool SwapSides(float[] a, float[] b)
        {
            int na = a.Length, nb = b.Length;
            double hx = (a[2] - a[0]) + (b[2] - b[0]), hz = (a[3] - a[1]) + (b[3] - b[1]);
            double length = Math.Sqrt(hx * hx + hz * hz);
            if (length < 1e-6) return false;
            hx /= length;
            hz /= length;
            // Across the way: positive to the left of the heading (x right, z ahead).
            double startAcross = Across(hx, hz, b[0] - (double)a[0], b[1] - (double)a[1]);
            double endAcross = Across(hx, hz, b[nb - 2] - (double)a[na - 2], b[nb - 1] - (double)a[na - 1]);
            if (Math.Abs(startAcross) < SideBySide || Math.Abs(endAcross) < SideBySide) return false;
            return (startAcross > 0) != (endAcross > 0);
        }

        static double Across(double hx, double hz, double dx, double dz) => hx * dz - hz * dx;

        /// <summary>
        /// Whether a node's arms make a gore: three arms carrying cars, each one way, one coming in and two going out (a
        /// diverge) or two in and one out (a merge). A gore's arms meet at a sharp angle by design.
        /// </summary>
        public static bool IsGore(IReadOnlyList<JunctionArm> arms)
        {
            int cars = 0, ins = 0, outs = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArm arm = arms[i];
                if (!arm.CarriesCars) continue;
                cars++;
                if (arm.LanesIn > 0 && arm.LanesOut > 0) return false;
                if (arm.LanesIn > 0) ins++;
                else outs++;
            }

            return cars == 3 && ((ins == 1 && outs == 2) || (ins == 2 && outs == 1));
        }

        /// <summary>
        /// Whether a node is a motorway or trunk road's diverge or merge (#1250): a gore (<see cref="IsGore"/>) where
        /// exactly one car arm is a slip road and every car arm is a motorway or a trunk road. The road meshes draw it as
        /// a piece of its own, the carriageway through and the slip road growing from its edge, with no plate; the
        /// junction pass marks it (<see cref="ForkPiece"/>) so a missing plate there is not taken for a fault. Players'
        /// roads are never slip roads. The same answer as the shared classifier's fork with its slip road told by the link
        /// flag (<see cref="MotorwayForks.Classify"/>, <see cref="MotorwayForks.Fork.LinkTagged"/>), from lane counts only:
        /// the drawing's limits on angles, tunnels and length are not checked here.
        /// </summary>
        public static bool IsMotorwayFork(IReadOnlyList<JunctionArm> arms)
        {
            if (!IsGore(arms)) return false;
            int links = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArm arm = arms[i];
                if (!arm.CarriesCars) continue;
                if (arm.Class != (int)Lanes.RoadClass.Motorway && arm.Class != (int)Lanes.RoadClass.Trunk) return false;
                if (arm.Link) links++;
            }

            return links == 1;
        }

        /// <summary>
        /// Whether a node is a plain join the junction pass does not picture (#1240): two arms carrying cars, the same class
        /// and the same lanes. Its ways through are still checked.
        /// </summary>
        public static bool IsPlainJoin(IReadOnlyList<JunctionArm> arms)
        {
            int cars = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].CarriesCars) cars++;
            }

            return cars == 2 && !IsJunction(arms);
        }

        /// <summary>Whether two pieces of line cross strictly inside both (touching at an end does not count).</summary>
        static bool SegmentsCross(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            double d1 = Cross(cx, cz, dx, dz, ax, az), d2 = Cross(cx, cz, dx, dz, bx, bz);
            double d3 = Cross(ax, az, bx, bz, cx, cz), d4 = Cross(ax, az, bx, bz, dx, dz);
            const double eps = 1e-4;
            return ((d1 > eps && d2 < -eps) || (d1 < -eps && d2 > eps)) && ((d3 > eps && d4 < -eps) || (d3 < -eps && d4 > eps));
        }

        static double Cross(float ox, float oz, float px, float pz, float qx, float qz) =>
            ((double)px - ox) * ((double)qz - oz) - ((double)pz - oz) * ((double)qx - ox);

        /// <summary>
        /// The (in-arm, out-arm) pairs the junction allows, U-turns last, at most <paramref name="max"/>:
        /// the ones the pass asks the pathfinder about.
        /// </summary>
        public List<(int from, int to)> Pairs(int max)
        {
            var pairs = new List<(int from, int to)>();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < Exits.Length; i++)
                {
                    foreach (int to in Exits[i])
                    {
                        if ((to == i) != (pass == 1)) continue;
                        if (pairs.Count >= max) return pairs;
                        pairs.Add((i, to));
                    }
                }
            }

            return pairs;
        }

        /// <summary>The ways through, for junctions.tsv: each arm cars come in by and the arms they leave by, <c>0&gt;1,2 1&gt;- 2&gt;0</c>.</summary>
        public string Summary()
        {
            var text = new StringBuilder();
            for (int i = 0; i < Exits.Length; i++)
            {
                if (m_Arms[i].LanesIn == 0) continue;
                if (text.Length > 0) text.Append(' ');
                text.Append(i.ToString(CultureInfo.InvariantCulture)).Append('>');
                if (Exits[i].Count == 0) text.Append('-');
                for (int k = 0; k < Exits[i].Count; k++)
                {
                    if (k > 0) text.Append(',');
                    text.Append(Exits[i][k].ToString(CultureInfo.InvariantCulture));
                }
            }

            return text.Length == 0 ? "-" : text.ToString();
        }
    }
}
