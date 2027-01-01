using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Air
{
    /// <summary>What a fuel pipeline of an airport comes out at (issue #1442).</summary>
    public enum FuelSourceKind : byte
    {
        /// <summary>Nothing on the map: only a supplier far off (<see cref="AerodromeRules.FuelAssumedSupplierPct"/>).</summary>
        Assumed,

        /// <summary>A refinery of the city's economy: no more than it makes a day.</summary>
        Refinery,

        /// <summary>A tank farm, or a jetty that takes tankers of liquids.</summary>
        Depot,

        /// <summary>The city's oil products pipelines (issue #255), with a refinery, a depot or the map's edge on them.</summary>
        PipeNetwork,

        /// <summary>The map's edge: the supplier outside.</summary>
        MapEdge,

        /// <summary>Oil products pipelines that nothing puts fuel into: as <see cref="Assumed"/>.</summary>
        DryNetwork,
    }

    /// <summary>A refinery or a depot of the map that gives jet fuel.</summary>
    public sealed class FuelSource
    {
        public FuelSourceKind Kind;
        public MapPoint At;

        /// <summary>The most it gives a day, litres; -1: no limit (a depot, fed by ships).</summary>
        public long LitresPerDay = -1;

        long m_GivenL, m_GivenDay = long.MinValue;

        /// <summary>What it can still give on <paramref name="day"/>, litres.</summary>
        public long LeftL(long day) => LitresPerDay < 0 ? long.MaxValue : Math.Max(0, LitresPerDay - (m_GivenDay == day ? m_GivenL : 0));

        internal void Give(long litres, long day)
        {
            if (m_GivenDay != day) m_GivenL = 0;
            m_GivenDay = day;
            m_GivenL += litres;
        }
    }

    /// <summary>What a pipeline of an airport comes out at, and the most that brings a day.</summary>
    public struct FuelLink
    {
        public FuelSourceKind Kind;

        /// <summary>The oil products network's id (<see cref="PipelineNetwork.Id"/>), or -1.</summary>
        public int Network;

        /// <summary>The source's place in <see cref="FuelMap.Sources"/>, or -1.</summary>
        public int Source;

        /// <summary>The most it brings a day, litres, and how much of that the source on the map gives: the distant supplier tops it up to its own share.</summary>
        public long LitresPerDay, FromSourceL;
    }

    /// <summary>
    /// Where the airports' fuel comes from on this map (issue #1442, docs/AVIATION.md
    /// "Fuel"): the refineries, the depots, the oil products pipelines and the
    /// roads out. A pipeline's far end (the one not at a farm) joins an oil
    /// products network, a refinery or a depot within <see cref="OilPipelines.ReachM"/>,
    /// or the map's edge; the one that gives most is used. Plain whole-number
    /// arithmetic on saved state, in a fixed order, so every machine agrees.
    /// </summary>
    public sealed partial class FuelMap
    {
        /// <summary>The city's oil pipelines; null: none.</summary>
        public OilPipelines Pipes;

        /// <summary>The refineries (by firm) and the depots (by jetty), in that order.</summary>
        public readonly List<FuelSource> Sources = new List<FuelSource>();

        /// <summary>Where roads come into the map, in the links' order: a road tanker comes in there when the map has no refinery or depot.</summary>
        public readonly List<MapPoint> RoadsIn = new List<MapPoint>();

        /// <summary>The weight of litres of jet fuel, 0.8 kg each.</summary>
        public static long Kg(long litres) => litres / 5 * 4 + litres % 5 * 4 / 5;

        /// <summary>The litres of a weight of jet fuel.</summary>
        public static long Litres(long kg) => kg / 4 * 5 + kg % 4 * 5 / 4;

        static MapPoint Point((float x, float z) p) => new MapPoint((int)Math.Round(p.x), (int)Math.Round(p.z));

        /// <summary>The end of a pipeline that goes to its supplier: the one that is not at a farm (its last when neither or both are).</summary>
        public static (float x, float z) FarEnd(AirportPlan plan, AirportPart pipeline, AerodromeRules rules)
        {
            (float x, float z) first = pipeline.Points[0], last = pipeline.Points[pipeline.Points.Count - 1];
            return AirportFuel.Joins(plan, last, long.MaxValue, rules) && !AirportFuel.Joins(plan, first, long.MaxValue, rules) ? first : last;
        }

        /// <summary>Looks up what each pipeline of a plan comes out at on <paramref name="day"/> (<see cref="AirportFuelState.Links"/>), sharing what a source or a network has left between them.</summary>
        public void Link(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            if (plan == null) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            var links = new Dictionary<int, FuelLink>();
            var netTaken = new Dictionary<int, long>();
            var sourceTaken = new long[Sources.Count];   // by the plan's pipelines before, straight or over a network
            foreach (AirportPart p in plan.Of(AirportPartKind.FuelPipeline))
            {
                if (p.Points.Count < 2) continue;
                FuelLink link = LinkOf(FarEnd(plan, p, r), AirportFuel.PipelineLitresPerDay(p, r), day, r, netTaken, sourceTaken);
                links[p.Id] = link;
                if (!AirportFuel.Brings(plan, p, day, r)) continue;
                if (link.Network >= 0)
                {
                    netTaken.TryGetValue(link.Network, out long taken);
                    netTaken[link.Network] = taken + link.FromSourceL;
                    if (FedL(link.Network, day, null) != long.MaxValue) TakeFrom(link.Network, link.FromSourceL, day, sourceTaken);
                }

                if (link.Source >= 0) sourceTaken[link.Source] += link.FromSourceL;
            }

            plan.Fuel.Links = links;
            plan.Fuel.RailLitresPerDay = RailL(plan, day, r);   // issue #1421
        }

        FuelLink LinkOf((float x, float z) end, long flow, long day, AerodromeRules rules, Dictionary<int, long> netTaken, long[] sourceTaken)
        {
            MapPoint at = Point(end);
            var best = new FuelLink { Kind = FuelSourceKind.Assumed, Network = -1, Source = -1, FromSourceL = -1 };
            void Offer(FuelSourceKind kind, int network, int source, long litres)
            {
                litres = Math.Max(0, Math.Min(litres, flow));
                if (litres > best.FromSourceL) best = new FuelLink { Kind = kind, Network = network, Source = source, FromSourceL = litres };
            }

            int net = Pipes?.NetworkFor(at, TankFarmPipelines.FuelOil) ?? -1;
            bool dry = false;
            if (net >= 0)
            {
                netTaken.TryGetValue(net, out long taken);
                long fed = FedL(net, day, sourceTaken);
                dry = fed < 0;
                if (!dry) Offer(FuelSourceKind.PipeNetwork, net, -1, Math.Min(Litres(Pipes.RoomKg(net, day)) - taken, fed));
            }

            if (Pipes != null && Pipes.AtEdge(at)) Offer(FuelSourceKind.MapEdge, -1, -1, flow);
            for (int i = 0; i < Sources.Count; i++)
            {
                if (Sources[i].At.DistanceTo(at) <= OilPipelines.ReachM) Offer(Sources[i].Kind, -1, i, Sources[i].LeftL(day) - sourceTaken[i]);
            }

            if (best.FromSourceL < 0)
            {
                best.FromSourceL = 0;
                if (dry) best.Kind = FuelSourceKind.DryNetwork;
            }

            best.LitresPerDay = Math.Max(best.FromSourceL, (long)Math.Round(flow * rules.FuelAssumedSupplierPct / 100.0));
            return best;
        }

        /// <summary>What is put into a network a day, litres: no limit with a depot or the map's edge on it, else what its refineries have left after <paramref name="taken"/> of each (null: nothing); -1 when nothing is on it.</summary>
        long FedL(int network, long day, long[] taken)
        {
            foreach (PipelineNetwork n in Pipes.Networks)
            {
                if (n.Id != network) continue;
                foreach (MapPoint node in n.Nodes)
                {
                    if (Pipes.AtEdge(node)) return long.MaxValue;
                }
            }

            long sum = -1;
            for (int i = 0; i < Sources.Count; i++)
            {
                FuelSource s = Sources[i];
                if (Pipes.NetworkFor(s.At, TankFarmPipelines.FuelOil) != network) continue;
                long left = s.LeftL(day);
                if (left == long.MaxValue) return left;
                sum = Math.Max(0, sum) + Math.Max(0, left - (taken != null ? taken[i] : 0));
            }

            return sum;
        }

        /// <summary>Adds what a network's refineries put into it for <paramref name="litres"/> to <paramref name="taken"/>, one refinery after the other, as <see cref="Carry"/> books it.</summary>
        void TakeFrom(int network, long litres, long day, long[] taken)
        {
            for (int i = 0; i < Sources.Count && litres > 0; i++)
            {
                if (Pipes.NetworkFor(Sources[i].At, TankFarmPipelines.FuelOil) != network) continue;
                long gives = Math.Max(0, Math.Min(litres, Sources[i].LeftL(day) - taken[i]));
                taken[i] += gives;
                litres -= gives;
            }
        }

        /// <summary>Books the litres a plan's pipelines brought on <paramref name="day"/> on their networks and refineries, pipeline by pipeline.</summary>
        public void Carry(AirportPlan plan, long litres, long day, AerodromeRules rules = null)
        {
            if (plan?.Fuel.Links == null) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            foreach (AirportPart p in plan.Of(AirportPartKind.FuelPipeline))
            {
                if (litres <= 0) return;
                if (!AirportFuel.Brings(plan, p, day, r) || !plan.Fuel.Links.TryGetValue(p.Id, out FuelLink link)) continue;
                long part = Math.Min(litres, link.LitresPerDay);
                litres -= part;
                part = Math.Min(part, link.FromSourceL);
                if (part <= 0) continue;
                if (link.Source >= 0) Sources[link.Source].Give(part, day);
                if (link.Network < 0) continue;
                bool unlimited = FedL(link.Network, day, null) == long.MaxValue;
                Pipes.Carry(link.Network, Kg(part), day);
                if (unlimited) continue;
                foreach (FuelSource s in Sources)
                {
                    if (part <= 0) break;
                    if (Pipes.NetworkFor(s.At, TankFarmPipelines.FuelOil) != link.Network) continue;
                    long gives = Math.Min(part, s.LeftL(day));
                    s.Give(gives, day);
                    part -= gives;
                }
            }
        }

        /// <summary>Where a rack's road tankers load: the nearest refinery at work or depot, else where the nearest road comes into the map; false with neither.</summary>
        public bool TankersFrom((float x, float z) rack, out MapPoint from)
        {
            MapPoint at = Point(rack);
            from = default;
            long best = long.MaxValue;
            foreach (FuelSource s in Sources)
            {
                if (s.LitresPerDay == 0) continue;
                long d = s.At.DistanceTo(at);
                if (d >= best) continue;
                best = d;
                from = s.At;
            }

            if (best != long.MaxValue) return true;
            foreach (MapPoint p in RoadsIn)
            {
                long d = p.DistanceTo(at);
                if (d >= best) continue;
                best = d;
                from = p;
            }

            return best != long.MaxValue;
        }
    }
}
