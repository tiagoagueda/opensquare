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
    /// side has nothing left of its own.</item>
    /// <item>Once everyone is served, two national grids at either end trade
    /// what room is left on the link, from the cheaper to the dearer
    /// (<see cref="PowerResult.SourceTransit"/>).</item>
    /// </list>
    /// The sending side gives what arrives and the losses. The converters hold
    /// the transfer within the rating, so a link never trips, and as it is no
    /// path the flow finds for itself it closes no loop between the networks.
    /// Links are worked one at a time, in the order they were built: power does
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
            var merits = new SortedSet<long>();
            foreach (UtilitySource s in graph.Sources) merits.Add(s.Merit);

            // What a source costs where it stands (link -1), then what it costs across each link.
            var steps = new List<(long cost, int link, long merit)>();
            foreach (long m in merits)
            {
                steps.Add((m, -1, m));
                for (int d = 0; d < graph.Direct.Count; d++) steps.Add((graph.Direct[d].CostAcross(m), d, m));
            }

            steps.Sort();
            long served = 0;
            foreach ((long _, int d, long merit) in steps)
            {
                if (d < 0)
                {
                    for (int i = 0; i < graph.Sources.Count; i++)
                    {
                        if (b.SourceArc[i] < 0 && graph.Sources[i].Merit == merit)
                        {
                            b.SourceArc[i] = b.Net.AddArc(b.S, b.Node[graph.Sources[i].Node], graph.Sources[i].Capacity);
                        }
                    }

                    if (served < wanted) served += b.Net.Augment(b.S, b.T);
                    continue;
                }

                if (served >= wanted) continue;
                UtilityGraphLink l = graph.Links[graph.Direct[d].Link];
                long[] held = Hold(graph, b, i => graph.Sources[i].Merit > merit);
                served += Transfer(graph, b, d, !l.NeedsLiveEnds || live[l.B], !l.NeedsLiveEnds || live[l.A]);
                Release(b, held);
            }

            return served;
        }

        /// <summary>
        /// Opens link <paramref name="d"/> for one step and shuts it at what it then carries. A trial run finds what the
        /// far side takes; the sending side then gives the losses of that first and what is left up to it after.
        /// A link already carrying power one way takes no more the other way. Returns what arrived.
        /// </summary>
        static long Transfer(UtilityGraph graph, Built b, int d, bool toB, bool toA)
        {
            DirectCurrentLink link = graph.Direct[d];
            int arc = b.DirectArc[d];
            long now = b.Net.Flow(arc);
            long room = Math.Max(0, link.MostDelivered - Math.Abs(now));
            b.Net.SetResidual(arc, toB && now >= 0 ? room : 0, toA && now <= 0 ? room : 0);
            long[] before = b.Net.SaveFlow();
            b.Net.Augment(b.S, b.T);
            long more = b.Net.Flow(arc) - now;
            b.Net.RestoreFlow(before);
            b.Net.SetResidual(arc, 0, 0);
            if (more == 0) return 0;

            int lossArc = more > 0 ? b.LossArcA[d] : b.LossArcB[d];
            b.Net.SetResidual(lossArc, Math.Max(0, link.LossDelivering(Math.Abs(now + more)) - b.DirectLoss[d]), 0);
            b.DirectLoss[d] += b.Net.Augment(b.S, b.T);
            b.Net.SetResidual(lossArc, 0, 0);

            b.Net.SetResidual(arc, Math.Max(0, more), Math.Max(0, -more));
            long arrived = b.Net.Augment(b.S, b.T);
            b.Net.SetResidual(arc, 0, 0);
            return arrived;
        }

        /// <summary>
        /// Two national grids trade across a link once everyone is served: what the cheaper one's connection has spare goes
        /// to the dearer one's, as far as the link and both connections have room, where the difference pays for the losses.
        /// </summary>
        static void TradeAcross(UtilityGraph graph, Built b, PowerResult result)
        {
            int[] network = Networks(graph, result.LinkTripped);
            for (int d = 0; d < graph.Direct.Count; d++)
            {
                DirectCurrentLink link = graph.Direct[d];
                UtilityGraphLink l = graph.Links[link.Link];
                int a = network[l.A], z = network[l.B];
                long priceA = GridPrice(graph, network, a), priceB = GridPrice(graph, network, z);
                if (a == z || priceA < 0 || priceB < 0) continue;
                bool toB = link.CostAcross(priceA) < priceB;
                if (!toB && link.CostAcross(priceB) >= priceA) continue;
                int from = toB ? a : z, to = toB ? z : a;
                long price = toB ? priceA : priceB;

                long[] held = Hold(graph, b, i => !(graph.Sources[i].Outside && network[graph.Sources[i].Node] == from && graph.Sources[i].Merit == price));
                var gave = new long[graph.Sources.Count];
                var takes = new List<(int source, int arc)>();
                for (int i = 0; i < gave.Length; i++)
                {
                    UtilitySource s = graph.Sources[i];
                    gave[i] = b.Net.Flow(b.SourceArc[i]);
                    // A connection takes power in when none comes out of it.
                    if (s.Outside && network[s.Node] == to && gave[i] == 0 && s.Merit > link.CostAcross(price))
                    {
                        takes.Add((i, b.Net.AddArc(b.Node[s.Node], b.T, s.Capacity)));
                    }
                }

                Transfer(graph, b, d, toB, !toB);
                foreach ((int source, int arc) in takes)
                {
                    result.SourceTransit[source] -= b.Net.Flow(arc);
                    b.Net.SetResidual(arc, 0, 0);
                }

                for (int i = 0; i < gave.Length; i++) result.SourceTransit[i] += b.Net.Flow(b.SourceArc[i]) - gave[i];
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
                result.Direct[d] = new DirectCurrentFlow
                {
                    Delivered = delivered, Sent = sent,
                    PriceA = SidePrice(graph, network, network[l.A], result), PriceB = SidePrice(graph, network, network[l.B], result),
                };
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

        /// <summary>The cheapest national-grid connection of a network, cents a MWh; -1 without one.</summary>
        static long GridPrice(UtilityGraph graph, int[] network, int side)
        {
            long price = -1;
            foreach (UtilitySource s in graph.Sources)
            {
                if (s.Outside && s.Capacity > 0 && network[s.Node] == side && (price < 0 || s.Merit < price)) price = s.Merit;
            }

            return price;
        }

        /// <summary>Which alternating-current network each node is in: joined by lines and transformers still on, not by direct-current links.</summary>
        static int[] Networks(UtilityGraph graph, bool[] tripped)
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
                if (tripped[i] || l.Kind == UtilityLinkKind.DirectCurrent) continue;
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
