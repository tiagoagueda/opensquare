using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// Direct-current links in the power solve (issue #1756). A link is a
    /// controlled transfer between the two networks its converter stations
    /// join, set by one rule: from the side with power to spare to the side
    /// that is short of it or pays more for it, up to what the link carries.
    /// <list type="number">
    /// <item>Each network first serves itself, a merit at a time, with every link shut.</item>
    /// <item>After the sources of a merit, each link opens for what they have
    /// spare: it brings the other side what that side could only have made
    /// dearer, the link's losses counted in the price. So power crosses only
    /// when the difference in price pays for the losses, or when the other
    /// side has nothing left of its own. A national grid's power costs the
    /// city the same on either side of a link (<see cref="UtilitySource.Merit"/>;
    /// it buys what arrives): the grids' own prices only choose between two
    /// grids, so no plant dearer than buying runs because of a link.</item>
    /// <item>Once a link's two sides are served, two national grids at either
    /// end trade what room is left on it, from the cheaper to the dearer
    /// (<see cref="PowerResult.SourceTransit"/>).</item>
    /// </list>
    /// The sending side gives what arrives and the losses. The converters hold
    /// the transfer within the rating, so a link never trips, and as it is no
    /// path the flow finds for itself it closes no loop between the networks.
    /// Links are worked one at a time, in the order <see cref="DirectCurrent.Join"/> found them: power does
    /// not pass through a network with no supply of its own from one link to the next.
    /// </summary>
    public static partial class PowerSolver
    {
        static void AddDirect(UtilityGraph graph, ref Built b)
        {
            int n = graph.Direct.Count;
            b.DirectArc = new int[n];
            b.LossArcA = new int[n];
            b.LossArcB = new int[n];
            b.DirectLoss = new long[n];
            b.TransitSent = new long[graph.Sources.Count];
            b.TransitTaken = new long[graph.Sources.Count];
            b.LinkLoss = new long[graph.Sources.Count];
            for (int d = 0; d < n; d++)
            {
                UtilityGraphLink l = graph.Links[graph.Direct[d].Link];
                b.DirectArc[d] = b.Net.AddArc(b.Node[l.A], b.Node[l.B], 0);
                b.LossArcA[d] = b.Net.AddArc(b.Node[l.A], b.T, 0);
                b.LossArcB[d] = b.Net.AddArc(b.Node[l.B], b.T, 0);
            }
        }

        /// <summary>As <see cref="Supply"/>, with what crosses the direct-current links in its place in the merit order.</summary>
        static long SupplyAcross(UtilityGraph graph, Built b, long wanted, bool[] tripped)
        {
            bool[] live = graph.ConnectedToSupply(tripped);

            // What each source costs the city, then its price in its own grid: where it stands (link -1), and across each link.
            var steps = new SortedSet<(long cost, long price, int link)>();
            foreach (UtilitySource s in graph.Sources)
            {
                steps.Add((s.Merit, s.Price, -1));
                for (int d = 0; d < graph.Direct.Count; d++)
                {
                    (long cost, long price) = CostAcross(graph.Direct[d], s);
                    steps.Add((cost, price, d));
                }
            }

            long served = 0;
            foreach ((long cost, long price, int d) in steps)
            {
                if (d < 0)
                {
                    for (int i = 0; i < graph.Sources.Count; i++)
                    {
                        if (b.SourceArc[i] < 0 && graph.Sources[i].Merit == cost && graph.Sources[i].Price == price)
                        {
                            b.SourceArc[i] = b.Net.AddArc(b.S, b.Node[graph.Sources[i].Node], graph.Sources[i].Capacity);
                        }
                    }

                    if (served < wanted) served += b.Net.Augment(b.S, b.T);
                    continue;
                }

                if (served >= wanted) continue;
                UtilityGraphLink l = graph.Links[graph.Direct[d].Link];
                long[] held = Hold(graph, b, i => CostAcross(graph.Direct[d], graph.Sources[i]).CompareTo((cost, price)) > 0);
                served += Transfer(graph, b, d, !l.NeedsLiveEnds || live[l.B], !l.NeedsLiveEnds || live[l.A], b.LinkLoss);
                Release(b, held);
            }

            return served;
        }

        /// <summary>
        /// What a source costs the city across a link, and its price there. A plant burns fuel for what the link loses;
        /// from a national grid the city buys only what arrives.
        /// </summary>
        static (long cost, long price) CostAcross(DirectCurrentLink link, in UtilitySource s)
        {
            long price = link.CostAcross(s.Price);
            return (s.Outside ? s.Merit : price, price);
        }

        /// <summary>
        /// Opens every link as far as it may still carry more the way it carries now, to read the cut: room left on a link
        /// is supply within reach. The flow stays as it is, and nothing is sent.
        /// </summary>
        static void OpenDirect(UtilityGraph graph, Built b, bool[] tripped)
        {
            bool[] live = graph.ConnectedToSupply(tripped);
            for (int d = 0; d < graph.Direct.Count; d++)
            {
                UtilityGraphLink l = graph.Links[graph.Direct[d].Link];
                Open(graph.Direct[d], b, d, !l.NeedsLiveEnds || live[l.B], !l.NeedsLiveEnds || live[l.A]);
            }
        }

        static void ShutDirect(Built b)
        {
            foreach (int arc in b.DirectArc) b.Net.SetResidual(arc, 0, 0);
        }

        /// <summary>Opens a link for the room it has left; one already carrying power one way takes no more the other way.</summary>
        static void Open(DirectCurrentLink link, Built b, int d, bool toB, bool toA)
        {
            long now = b.Net.Flow(b.DirectArc[d]);
            long room = Math.Max(0, link.MostDelivered - Math.Abs(now));
            b.Net.SetResidual(b.DirectArc[d], toB && now >= 0 ? room : 0, toA && now <= 0 ? room : 0);
        }

        /// <summary>
        /// Opens link <paramref name="d"/> for one step and shuts it at what it then carries. A trial run finds what the
        /// far side takes; the sending side then gives the losses of that first and what is left up to it after.
        /// Each source's share of the losses is added to <paramref name="losses"/>, where given. Returns what arrived.
        /// </summary>
        static long Transfer(UtilityGraph graph, Built b, int d, bool toB, bool toA, long[] losses)
        {
            DirectCurrentLink link = graph.Direct[d];
            int arc = b.DirectArc[d];
            long now = b.Net.Flow(arc);
            Open(link, b, d, toB, toA);
            long[] before = b.Net.SaveFlow();
            b.Net.Augment(b.S, b.T);
            long more = b.Net.Flow(arc) - now;
            b.Net.RestoreFlow(before);
            b.Net.SetResidual(arc, 0, 0);
            if (more == 0) return 0;

            int lossArc = more > 0 ? b.LossArcA[d] : b.LossArcB[d];
            b.Net.SetResidual(lossArc, Math.Max(0, link.LossDelivering(Math.Abs(now + more)) - b.DirectLoss[d]), 0);
            AddOutputs(b, losses, -1);
            b.DirectLoss[d] += b.Net.Augment(b.S, b.T);
            AddOutputs(b, losses, 1);
            b.Net.SetResidual(lossArc, 0, 0);

            b.Net.SetResidual(arc, Math.Max(0, more), Math.Max(0, -more));
            long arrived = b.Net.Augment(b.S, b.T);
            b.Net.SetResidual(arc, 0, 0);
            return arrived;
        }

        /// <summary>Adds what every source gives now, times <paramref name="sign"/>, to <paramref name="to"/>.</summary>
        static void AddOutputs(Built b, long[] to, int sign)
        {
            for (int i = 0; to != null && i < to.Length; i++)
            {
                if (b.SourceArc[i] >= 0) to[i] += sign * b.Net.Flow(b.SourceArc[i]);
            }
        }

        /// <summary>
        /// Two national grids trade across a link once everyone on its two sides is served: what the cheaper one's connection
        /// has spare goes to the dearer one's, as far as the link and both connections have room, where the difference pays
        /// for the losses. A connection may take from one link what it sends over another, each up to its capacity.
        /// </summary>
        static void TradeAcross(UtilityGraph graph, Built b, PowerResult result)
        {
            int[] network = Networks(graph, result.LinkTripped);
            var shedding = new HashSet<int>();
            for (int i = 0; i < result.Consumer.Length; i++)
            {
                if (result.Consumer[i] == PowerService.Shed) shedding.Add(network[graph.Consumers[i].Node]);
            }

            for (int d = 0; d < graph.Direct.Count; d++)
            {
                DirectCurrentLink link = graph.Direct[d];
                UtilityGraphLink l = graph.Links[link.Link];
                int a = network[l.A], z = network[l.B];
                if (shedding.Contains(a) || shedding.Contains(z)) continue;
                long priceA = GridPrice(graph, network, a), priceB = GridPrice(graph, network, z);
                if (a == z || priceA < 0 || priceB < 0) continue;
                bool toB = link.CostAcross(priceA) < priceB;
                if (!toB && link.CostAcross(priceB) >= priceA) continue;
                int from = toB ? a : z, to = toB ? z : a;
                long price = toB ? priceA : priceB;

                long[] held = Hold(graph, b, i => !(graph.Sources[i].Outside && network[graph.Sources[i].Node] == from && graph.Sources[i].Price == price));
                var takes = new List<(int source, int arc)>();
                for (int i = 0; i < graph.Sources.Count; i++)
                {
                    UtilitySource s = graph.Sources[i];
                    // A connection takes power in when those it serves take none out of it.
                    if (!s.Outside || network[s.Node] != to || b.Net.Flow(b.SourceArc[i]) > b.TransitSent[i] || s.Price <= link.CostAcross(price)) continue;
                    long room = s.Capacity - b.TransitTaken[i];
                    if (room > 0) takes.Add((i, b.Net.AddArc(b.Node[s.Node], b.T, room)));
                }

                AddOutputs(b, b.TransitSent, -1);
                Transfer(graph, b, d, toB, !toB, null);
                AddOutputs(b, b.TransitSent, 1);
                foreach ((int source, int arc) in takes)
                {
                    b.TransitTaken[source] += b.Net.Flow(arc);
                    b.Net.SetResidual(arc, 0, 0);
                }

                Release(b, held);
            }
        }

        static void FinishDirect(UtilityGraph graph, Built b, PowerResult result)
        {
            int[] network = Networks(graph, result.LinkTripped);
            result.Direct = new DirectCurrentFlow[graph.Direct.Count];
            for (int d = 0; d < graph.Direct.Count; d++)
            {
                DirectCurrentLink link = graph.Direct[d];
                UtilityGraphLink l = graph.Links[link.Link];
                long delivered = b.Net.Flow(b.DirectArc[d]);
                long sent = delivered == 0 ? 0 : Math.Abs(delivered) + b.DirectLoss[d];
                long priceA = SidePrice(graph, network, network[l.A], result), priceB = SidePrice(graph, network, network[l.B], result);
                if (delivered > 0) priceB = PriceReceiving(graph, network, network[l.B], link, priceA, priceB);
                else if (delivered < 0) priceA = PriceReceiving(graph, network, network[l.A], link, priceB, priceA);
                result.Direct[d] = new DirectCurrentFlow { Delivered = delivered, Sent = sent, PriceA = priceA, PriceB = priceB };
                long signed = delivered < 0 ? -sent : sent;
                result.LinkFlow[link.Link] = signed;
                for (int i = 0; i < link.Cables.Length; i++) result.LinkFlow[link.Cables[i]] = link.Along[i] ? signed : -signed;
            }
        }

        /// <summary>What electricity costs on one side of a link: at its national grid, else the dearest source running there; -1 when none is.</summary>
        static long SidePrice(UtilityGraph graph, int[] network, int side, PowerResult result)
        {
            long price = GridPrice(graph, network, side);
            if (price >= 0) return price;
            for (int i = 0; i < graph.Sources.Count; i++)
            {
                if (network[graph.Sources[i].Node] == side && result.SourceOutput[i] > 0) price = Math.Max(price, graph.Sources[i].Merit);
            }

            return price;
        }

        /// <summary>
        /// The price where a link's power arrives. Without a national grid there, a source of that side cheaper than what
        /// the link brings gives all it can and prices nothing: the last megawatt-hour is the link's, and the side has no
        /// price of its own (-1), as when nothing runs there. A dearer one still running sets the price.
        /// </summary>
        static long PriceReceiving(UtilityGraph graph, int[] network, int side, DirectCurrentLink link, long sending, long own) =>
            own >= 0 && GridPrice(graph, network, side) < 0 && own < link.CostAcross(sending) ? -1 : own;

        /// <summary>The cheapest national-grid connection of a network, cents a MWh; -1 without one.</summary>
        static long GridPrice(UtilityGraph graph, int[] network, int side)
        {
            long price = -1;
            foreach (UtilitySource s in graph.Sources)
            {
                if (s.Outside && s.Capacity > 0 && network[s.Node] == side && (price < 0 || s.Price < price)) price = s.Price;
            }

            return price;
        }

        /// <summary>
        /// Which alternating-current network each node is in: joined by lines and transformers still on, not by direct-current
        /// links. Without <paramref name="crossings"/> not by the cables that cross either (<see cref="UtilityGraphLink.Crossing"/>).
        /// </summary>
        internal static int[] Networks(UtilityGraph graph, bool[] tripped = null, bool crossings = true)
        {
            int n = graph.Nodes.Count;
            var root = new int[n];
            for (int i = 0; i < n; i++) root[i] = i;
            int Root(int i)
            {
                while (root[i] != i) i = root[i] = root[root[i]];
                return i;
            }

            for (int i = 0; i < graph.Links.Count; i++)
            {
                UtilityGraphLink l = graph.Links[i];
                if (tripped?[i] == true || l.Kind == UtilityLinkKind.DirectCurrent || l.Crossing && !crossings) continue;
                int a = Root(l.A), b = Root(l.B);
                if (a != b) root[Math.Max(a, b)] = Math.Min(a, b);
            }

            for (int i = 0; i < n; i++) root[i] = Root(i);
            return root;
        }

        /// <summary>Holds back what the sources picked have left; <see cref="Release"/> gives it back.</summary>
        static long[] Hold(UtilityGraph graph, Built b, Func<int, bool> which)
        {
            var held = new long[graph.Sources.Count];
            for (int i = 0; i < held.Length; i++)
            {
                if (b.SourceArc[i] < 0 || !which(i)) continue;
                held[i] = b.Net.Residual(b.SourceArc[i]);
                b.Net.AddCapacity(b.SourceArc[i], -held[i]);
            }

            return held;
        }

        static void Release(Built b, long[] held)
        {
            for (int i = 0; i < held.Length; i++)
            {
                if (held[i] > 0) b.Net.AddCapacity(b.SourceArc[i], held[i]);
            }
        }
    }
}
