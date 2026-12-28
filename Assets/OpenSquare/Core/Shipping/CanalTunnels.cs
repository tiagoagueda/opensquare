using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Shipping
{
    /// <summary>
    /// A canal through a hill (#1679): one level stretch of still water between open water at both ends, in a bore for one
    /// class of boats. Its water is a stretch of its own: it takes no part in the water simulation, so nothing flows
    /// through it, no flood passes and no lock is fed by it.
    /// </summary>
    public static class CanalTunnels
    {
        /// <summary>The smallest class offered: no boat of the game fits the narrow boats' tunnels (<see cref="TunnelLineProfiles.CanalBoats"/>[0]).</summary>
        public const int FirstClass = 1;

        /// <summary>Most the water's level may differ between the ends, metres; more needs a lock outside.</summary>
        public const float LevelApart = 0.3f;

        /// <summary>Boats creep through, metres a second (an estimate: some 4 km/h, half the speed on an open canal).</summary>
        public const float Speed = 1.1f;

        /// <summary>The longest tunnel worked one way at a time, metres: boats look no farther along a narrow stretch before they go in (<see cref="BoatSpacingRules"/>).</summary>
        public const float LongestOneWay = 3_000f;

        /// <summary>The longest open cutting from the water to the hill, metres; the rest is the canal's own to dig.</summary>
        public const float LongestCutting = 150f;

        public const float LongestTunnel = 20_000f;

        /// <summary>Most points a canal tunnel's line may have.</summary>
        public const int MaxPoints = 32;

        /// <summary>The key a tunnel's nodes, lanes and roofs are on the water network under.</summary>
        public static long ShippingKey(int number) => (39L << 40) | (uint)number;

        public static bool IsClass(int boat) => boat >= FirstClass && boat < TunnelLineProfiles.CanalBoats.Length;

        /// <summary>The running surface is the water.</summary>
        public static TunnelDesigner.SectionFor Bore(int boat, bool twoWay, bool towpath) =>
            (shape, ground) => TunnelLineProfiles.Canal(TunnelLineProfiles.CanalBoats[boat], twoWay, towpath, shape);

        public static float TunnelFrom(int boat, bool twoWay, bool towpath) => TunnelDesigner.TunnelFrom(RoadEngineering.TunnelMinCover, Bore(boat, twoWay, towpath));

        /// <summary>The line at the water's level, a point at most every <paramref name="step"/> metres.</summary>
        public static List<Vector3> Route(IReadOnlyList<Vector2> line, float level, float step)
        {
            var route = new List<Vector3>();
            for (int i = 0; i < line.Count; i++)
            {
                if (i > 0)
                {
                    float length = Vector2.Distance(line[i - 1], line[i]);
                    if (length < 0.01f) continue;
                    int n = Math.Max(1, (int)Math.Ceiling(length / step));
                    for (int k = 1; k < n; k++)
                    {
                        Vector2 p = Vector2.Lerp(line[i - 1], line[i], k / (float)n);
                        route.Add(new Vector3(p.X, level, p.Y));
                    }
                }

                route.Add(new Vector3(line[i].X, level, line[i].Y));
            }

            return route;
        }

        /// <summary>
        /// The width the network's lane gets. A lane must be half as wide again as a boat's beam, and two boats pass only
        /// where there is room for both and the game's distances between them; a tunnel is as wide as its boats need.
        /// </summary>
        public static float LaneWidth(int boat, bool twoWay, WaterwayRules rules)
        {
            CanalBoatSize b = TunnelLineProfiles.CanalBoats[boat];
            float water = TunnelLineProfiles.CanalWaterWidth(b, twoWay);
            return Math.Max(water, twoWay ? 2f * b.Beam + 3f * SideMargin : b.Beam * rules.WidthPerBeam + 0.01f);
        }

        /// <summary><see cref="BoatSpacingRules"/>' room between two boats side by side.</summary>
        static readonly float SideMargin = new BoatSpacingRules().SideMargin;

        /// <summary>Why a tunnel between these waters cannot be, whatever the ground (English, marked for translation), or null.</summary>
        public static string Refusal(IReadOnlyList<Vector2> line, int boat, float levelA, float levelB)
        {
            if (!IsClass(boat)) return Translations.Mark("Unknown class of canal boat.");
            if (line == null || line.Count < 2) return Translations.Mark("A canal tunnel needs two ends.");
            if (float.IsNaN(levelA) || float.IsNaN(levelB))
            {
                // TRANSLATORS: Why a canal tunnel cannot be dug.
                return Translations.Mark("A canal tunnel starts and ends in water: dig the canal up to the hill first.");
            }

            if (Math.Abs(levelA - levelB) > LevelApart)
            {
                // TRANSLATORS: Why a canal tunnel cannot be dug.
                return Translations.Mark("The water is not at the same height at both ends: a lock outside has to level it.");
            }

            float length = 0f;
            for (int i = 1; i < line.Count; i++)
            {
                length += Vector2.Distance(line[i - 1], line[i]);
                if (i + 1 < line.Count)
                {
                    Vector2 a = Vector2.Normalize(line[i] - line[i - 1]), b = Vector2.Normalize(line[i + 1] - line[i]);
                    if (Vector2.Dot(a, b) < 0.866f)
                    {
                        // TRANSLATORS: Why a canal tunnel cannot be dug.
                        return Translations.Mark("A canal tunnel cannot turn so sharply.");
                    }
                }
            }

            return length > LongestTunnel ? Translations.Mark("The tunnel would be too long.") : null;
        }

        /// <summary>Why the tunnel as planned cannot be, or null.</summary>
        public static string Refusal(LineTunnelPlan plan, float length, bool twoWay)
        {
            if (plan.Pieces.Count == 0)
            {
                // TRANSLATORS: Why a canal tunnel cannot be dug.
                return Translations.Mark("There is no hill to go through here: dig an open canal.");
            }

            if (plan.Problem != null) return plan.Problem;
            if (plan.Pieces[0].From > LongestCutting || length - plan.Pieces[plan.Pieces.Count - 1].To > LongestCutting)
            {
                // TRANSLATORS: Why a canal tunnel cannot be dug.
                return Translations.Mark("The water ends too far from the hill: dig the canal closer first.");
            }

            // TRANSLATORS: Why a canal tunnel cannot be dug.
            return !twoWay && plan.Length > LongestOneWay ? Translations.Mark("A tunnel this long must be wide enough for two boats.") : null;
        }

        /// <summary>
        /// Puts a tunnel on the boats' network: a slow canal lane between its ends, each joined to the water nodes within
        /// <paramref name="reach"/>, and the bore's roof over it so that taller boats go another way. Returns the lane, or -1.
        /// </summary>
        public static int Link(WaterwayNetwork net, int number, IReadOnlyList<Vector2> line, int boat, bool twoWay, float reach = 300f) =>
            LinkAs(net, ShippingKey(number), line, boat, twoWay, reach);

        /// <summary>The same for any narrow stretch with water of its own, under <paramref name="key"/>: a canal bridge's (<see cref="CanalBridges"/>) too.</summary>
        internal static int LinkAs(WaterwayNetwork net, long key, IReadOnlyList<Vector2> line, int boat, bool twoWay, float reach)
        {
            if (net == null || line == null || line.Count < 2 || !IsClass(boat)) return -1;
            net.RemoveAdded(key);
            float width = LaneWidth(boat, twoWay, net.Rules), depth = TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[boat]) + 0.01f;
            int a = Join(net, line[0], depth, key, reach, width), b = Join(net, line[line.Count - 1], depth, key, reach, width);
            var via = new List<Vector2>();
            for (int i = 1; i + 1 < line.Count; i++) via.Add(line[i]);
            return net.AddLane(a, b, WaterwayKind.Canal, width, depth, Math.Min(Speed, net.Rules.CanalSpeed), via, key);
        }

        // Joined to the nodes of other waters only, not to the tunnel's other end.
        static int Join(WaterwayNetwork net, Vector2 at, float depth, long key, float reach, float width)
        {
            int node = net.AddNode(at, depth, key);
            foreach ((int id, float least) in Near(net, at, depth, key, reach)) net.AddLane(node, id, WaterwayKind.Fairway, width, least, float.PositiveInfinity, null, key);
            return node;
        }

        /// <summary>The nodes of other waters an end is joined to, the two nearest there is water to, and the least depth on the way.</summary>
        internal static List<(int id, float least)> Near(WaterwayNetwork net, Vector2 at, float depth, long key, float reach)
        {
            var found = new List<(int, float)>();
            var near = new List<(float d, int id)>();
            foreach (WaterwayNode n in net.Nodes)
            {
                if (n.Removed || n.Key == key) continue;
                float d = Vector2.Distance(n.Position, at);
                if (d <= reach) near.Add((d, n.Id));
            }

            near.Sort((x, y) => x.d != y.d ? x.d.CompareTo(y.d) : x.id.CompareTo(y.id));
            foreach ((float d, int id) in near)
            {
                if (found.Count >= 2) break;
                WaterwayNode other = net.Node(id);
                float least = Math.Min(depth, other.Depth);
                if (net.Grid != null)
                {
                    float between = net.Grid.LeastDepth(at, other.Position, skipEnds: true);
                    if (!(between >= net.Rules.MinDepth)) continue;
                    least = Math.Min(least, between);
                }

                found.Add((id, least));
            }

            return found;
        }

        /// <summary>Whether both ends of a tunnel on the network are still joined to other water (a canal dug again loses its nodes).</summary>
        public static bool Joined(WaterwayNetwork net, int number) => JoinedAs(net, ShippingKey(number));

        internal static bool JoinedAs(WaterwayNetwork net, long key)
        {
            int ends = 0, joined = 0;
            foreach (WaterwayNode n in net.Nodes)
            {
                if (n.Removed || n.Key != key) continue;
                ends++;
                foreach (WaterwayLane l in net.Lanes)
                {
                    if (l.Removed || (l.A != n.Id && l.B != n.Id) || net.Node(l.Other(n.Id)) == null || net.Node(l.Other(n.Id)).Key == key) continue;
                    joined++;
                    break;
                }
            }

            return ends == 2 && joined == 2;
        }

        /// <summary>The roof over the water half way through, as a crossing with the headroom its boats need.</summary>
        public static WaterwayCrossing Roof(int number, IReadOnlyList<Vector2> line, int boat, bool twoWay, WaterwayRules rules)
        {
            int k = line.Count / 2;
            Vector2 mid = (line[k - 1] + line[k]) * 0.5f, d = Vector2.Normalize(line[k] - line[k - 1]);
            var across = new Vector2(d.Y, -d.X) * (LaneWidth(boat, twoWay, rules) * 0.5f + 1f);
            // The network keeps its own margin over a boat; the bore has the class's height and a gap.
            return new WaterwayCrossing(ShippingKey(number), mid - across, mid + across, TunnelLineProfiles.CanalBoats[boat].AirDraught + rules.AirMargin + 0.01f);
        }
    }
}
