using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Utilities
{
    /// <summary>A converter station as the power graph sees it (issue #1756): where it joins its grid and its cable.</summary>
    public struct DirectCurrentStation
    {
        /// <summary>The graph's node on its alternating-current side, and on its cable's.</summary>
        public int GridNode, CableNode;

        /// <summary>Most it takes in, watts.</summary>
        public long Capacity;

        /// <summary>What it loses of the power through it, parts per million.</summary>
        public long LossPpm;

        /// <summary>Line-commutated: see <see cref="UtilityGraphLink.NeedsLiveEnds"/>.</summary>
        public bool LineCommutated;

        /// <summary>It stands outside the map, where the cable leaves it.</summary>
        public bool Outside;
    }

    /// <summary>Whether a converter station is one end of a link, or why it is not (issue #1756).</summary>
    public enum ConverterState : byte
    {
        /// <summary>A cable joins it to another station: the link works.</summary>
        Linked,
        /// <summary>No station at the other end of its cable, or no cable: it carries nothing.</summary>
        NoFarStation,
        /// <summary>The cable from it to another station carries another link already: each link needs a cable of its own.</summary>
        CableTaken,
    }

    /// <summary>
    /// A working direct-current link (issue #1756): two converter stations and
    /// the cable between them. Ratings are of the power sent, so what arrives
    /// is less by the losses: both stations' share of what passes through
    /// them, and the cable's, which grows with the square of its load
    /// (<see cref="Transmission.LinkLossWatts"/>).
    /// </summary>
    public sealed class DirectCurrentLink
    {
        /// <summary>The link in <see cref="UtilityGraph.Links"/> that stands for it, from station A's grid to station B's.</summary>
        public int Link;

        /// <summary>Its two stations, as places in the list <see cref="DirectCurrent.Join"/> was given.</summary>
        public int StationA, StationB;

        /// <summary>The pieces of its cable, as links in the graph, and whether each is laid from A to B.</summary>
        public int[] Cables;
        public bool[] Along;

        /// <summary>Most it can send, watts: the least of its stations and cable.</summary>
        public long Capacity;

        /// <summary>What both stations lose, parts per million of the power sent.</summary>
        public long StationLossPpm;

        /// <summary>Most that can arrive, watts.</summary>
        public long MostDelivered { get; private set; }

        UtilityGraph m_Graph;

        internal void Settle(UtilityGraph graph)
        {
            m_Graph = graph;
            MostDelivered = Math.Max(0, Capacity - LossSending(Capacity));
        }

        /// <summary>What the stations lose of <paramref name="sent"/> watts.</summary>
        public long StationLoss(long sent) => sent * StationLossPpm / 1_000_000;

        /// <summary>What the whole link loses of <paramref name="sent"/> watts.</summary>
        public long LossSending(long sent)
        {
            long loss = StationLoss(sent);
            foreach (int cable in Cables) loss += Transmission.LinkLossWatts(m_Graph.Links[cable], sent);
            return loss;
        }

        /// <summary>What the link loses so that <paramref name="delivered"/> watts arrive.</summary>
        public long LossDelivering(long delivered)
        {
            long sent = delivered;
            for (int i = 0; i < 4; i++) sent = delivered + LossSending(sent); // each round is some fifty times nearer
            return Math.Min(Capacity, sent) - delivered;
        }

        /// <summary>What a MWh that costs <paramref name="merit"/> cents on one side costs once across, its losses at full load paid for.</summary>
        public long CostAcross(long merit) => MostDelivered <= 0 ? long.MaxValue : (merit * Capacity + MostDelivered - 1) / MostDelivered;
    }

    /// <summary>What a direct-current link carried at a solve (issue #1756).</summary>
    public struct DirectCurrentFlow
    {
        /// <summary>Watts that arrive; positive from station A to station B.</summary>
        public long Delivered;

        /// <summary>Watts that leave the sending side: what arrives and the losses.</summary>
        public long Sent;

        /// <summary>What electricity costs on either side, cents a MWh; -1 where nothing runs to price it.</summary>
        public long PriceA, PriceB;

        public readonly long Loss => Sent - Math.Abs(Delivered);
    }

    /// <summary>
    /// Direct-current links (issue #1756, docs/design/NETWORKS.md "Direct-current
    /// links"): finds them among the cables and converter stations, and what
    /// one earns.
    /// </summary>
    public static class DirectCurrent
    {
        /// <summary>
        /// Finds the direct-current links of <paramref name="graph"/>, whose cables are already in it, and adds each as one
        /// link between its stations' grids. A cable carries nothing without a station at each end, and each link has a cable
        /// of its own all the way. A station's other end is the one farthest along the cables, so two links side by side
        /// (two cables through a tunnel, two stations at either end) come out as two. Returns how each station stands.
        /// </summary>
        public static ConverterState[] Join(UtilityGraph graph, IReadOnlyList<DirectCurrentStation> stations)
        {
            var states = new ConverterState[stations.Count];
            for (int i = 0; i < states.Length; i++) states[i] = ConverterState.NoFarStation;
            if (stations.Count < 2) return states;

            var next = new Dictionary<int, List<int>>();
            for (int i = 0; i < graph.Links.Count; i++)
            {
                UtilityGraphLink l = graph.Links[i];
                if (l.Kind != UtilityLinkKind.Line) continue;
                Add(next, l.A, i);
                Add(next, l.B, i);
            }

            var used = new HashSet<int>();
            for (int a = 0; a < stations.Count; a++)
            {
                if (states[a] == ConverterState.Linked) continue;
                Dictionary<int, (long metres, int by)> reached = Reach(graph, next, stations[a].CableNode, used);
                int far = -1;
                for (int b = 0; b < stations.Count; b++)
                {
                    if (states[b] == ConverterState.Linked || !MayPair(stations, a, b) || !reached.TryGetValue(stations[b].CableNode, out (long metres, int by) at)) continue;
                    if (far < 0 || at.metres > reached[stations[far].CableNode].metres) far = b;
                }

                if (far < 0) continue;
                AddLink(graph, stations, Math.Min(a, far), Math.Max(a, far), a, reached, used);
                states[a] = states[far] = ConverterState.Linked;
            }

            for (int a = 0; a < stations.Count; a++)
            {
                if (states[a] == ConverterState.Linked) continue;
                Dictionary<int, (long metres, int by)> reached = Reach(graph, next, stations[a].CableNode, null);
                for (int b = 0; b < stations.Count; b++)
                {
                    if (MayPair(stations, a, b) && reached.ContainsKey(stations[b].CableNode)) states[a] = ConverterState.CableTaken;
                }
            }

            return states;
        }

        static bool MayPair(IReadOnlyList<DirectCurrentStation> stations, int a, int b) =>
            a != b && !(stations[a].Outside && stations[b].Outside) && stations[a].CableNode != stations[b].CableNode;

        static void Add(Dictionary<int, List<int>> next, int node, int link)
        {
            if (!next.TryGetValue(node, out List<int> links)) next[node] = links = new List<int>();
            links.Add(link);
        }

        /// <summary>
        /// The nodes the cables reach from <paramref name="start"/> without those <paramref name="used"/>, each with the
        /// shortest way there, metres, and the link it comes by (-1 for the start).
        /// </summary>
        static Dictionary<int, (long metres, int by)> Reach(UtilityGraph graph, Dictionary<int, List<int>> next, int start, HashSet<int> used)
        {
            var reached = new Dictionary<int, (long metres, int by)> { [start] = (0, -1) };
            var open = new SortedSet<(long metres, int node)> { (0, start) };
            while (open.Count > 0)
            {
                (long metres, int node) = open.Min;
                open.Remove((metres, node));
                if (!next.TryGetValue(node, out List<int> links)) continue;
                foreach (int i in links)
                {
                    if (used != null && used.Contains(i)) continue;
                    UtilityGraphLink l = graph.Links[i];
                    int w = l.A == node ? l.B : l.A;
                    long to = metres + Math.Max(1, l.LengthM);
                    if (reached.TryGetValue(w, out (long metres, int by) old))
                    {
                        if (old.metres <= to) continue;
                        open.Remove((old.metres, w));
                    }

                    reached[w] = (to, i);
                    open.Add((to, w));
                }
            }

            return reached;
        }

        /// <summary>Adds the link from station a to station b, along the way <paramref name="reached"/> from <paramref name="start"/>, one of the two.</summary>
        static void AddLink(UtilityGraph graph, IReadOnlyList<DirectCurrentStation> stations, int a, int b, int start,
            Dictionary<int, (long metres, int by)> reached, HashSet<int> used)
        {
            int other = start == a ? b : a;
            DirectCurrentStation from = stations[a], to = stations[b];
            var cables = new List<int>();
            var along = new List<bool>();
            long capacity = Math.Min(from.Capacity, to.Capacity), metres = 0;
            for (int v = stations[other].CableNode; v != stations[start].CableNode;)
            {
                int i = reached[v].by;
                used.Add(i);
                UtilityGraphLink l = graph.Links[i];
                cables.Add(i);
                along.Add(l.B == v == (start == a));
                capacity = Math.Min(capacity, l.Capacity);
                metres += l.LengthM;
                v = l.B == v ? l.A : l.B;
            }

            var link = new DirectCurrentLink
            {
                StationA = a, StationB = b, Cables = cables.ToArray(), Along = along.ToArray(),
                Capacity = capacity, StationLossPpm = from.LossPpm + to.LossPpm,
            };
            link.Link = graph.AddLink(new UtilityGraphLink
            {
                A = from.GridNode, B = to.GridNode, Kind = UtilityLinkKind.DirectCurrent, Capacity = capacity, LengthM = Math.Max(1, metres),
                NeedsLiveEnds = from.LineCommutated || to.LineCommutated, Tag = -1,
            });
            link.Settle(graph);
            graph.Direct.Add(link);
        }

        /// <summary>
        /// What a link earns an hour, cents: what arrives at the price where it arrives, less what is sent at the price where
        /// it is bought. The difference in price between its two ends, net of its losses, as real interconnectors earn
        /// (docs/RULESETS.md "Direct-current links"). A side with nothing running to price it counts at
        /// <paramref name="bulkPrice"/>; a link sent the dear way in a shortage earns nothing rather than pay.
        /// </summary>
        public static long RentCentsPerHour(in DirectCurrentFlow flow, long bulkPrice)
        {
            if (flow.Delivered == 0) return 0;
            long a = flow.PriceA < 0 ? bulkPrice : flow.PriceA, b = flow.PriceB < 0 ? bulkPrice : flow.PriceB;
            long from = flow.Delivered > 0 ? a : b, to = flow.Delivered > 0 ? b : a;
            return Math.Max(0, (Math.Abs(flow.Delivered) / 1_000 * to - flow.Sent / 1_000 * from) / 1_000);
        }
    }
}
