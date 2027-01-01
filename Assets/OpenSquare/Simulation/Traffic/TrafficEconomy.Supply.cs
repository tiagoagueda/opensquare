using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // Slow supply lines (issue #1694, docs/ECONOMY.md "The days on the way"): a drawn lorry at a freight yard stands for as many
    // real ones as the calendar runs faster than the traffic. Straight by road only some are drawn (TrafficEconomy.Reckoned.cs);
    // those of ships and of planes stand for themselves.
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>How many times as fast as the traffic and the trains the calendar runs: 1 without one.</summary>
        public int Pace => Calendar != null ? TransitSampling.Factor(Calendar().msPerTick, 1) : 1;

        // The other shipments of a lorry that fetched several off one train, by its agent: they arrive with its own (Vehicle.Shipment).
        readonly SortedDictionary<int, List<(long shipment, long kg)>> m_With = new();

        // What the last Drive sent last: its vehicle, or -1 and when the goods are there by estimate.
        int m_LastLorry = -1;
        ulong m_LastAt;

        /// <summary>How many times as fast as it drives a lorry is unloaded: by the calendar between a yard and a firm, where it stands for so many, and by <see cref="RoadPace"/> for every other.</summary>
        int PaceOf(int agent, Vehicle v) => v.Terminal != 0 || Rail.TryLorry(agent, out _) ? Pace : RoadPace;

        /// <summary>
        /// The goods one buyer has more of the same off the same train as <paramref name="first"/> of those that came off, taken
        /// out of the list to share its lorries: nobody sends a lorry for each order. Null: none.
        /// </summary>
        List<(long shipment, long kg)> TakeWith(int first, ref long kg, ref ulong start)
        {
            if (Pace <= 1) return null;
            Consignment goods = m_RailOff[first].Goods;
            List<(long shipment, long kg)> with = null;
            for (int i = first + 1; i < m_RailOff.Count; i++)
            {
                FreightUnloaded off = m_RailOff[i];
                Consignment c = off.Goods;
                if (off.Released || !c.IsImport || c.AtSiding || c.AlightKey != goods.AlightKey || c.ToFirm != goods.ToFirm || c.LinkId != goods.LinkId
                    || c.Good != goods.Good || c.Stock != goods.Stock || !c.To.Equals(goods.To) || !c.Yard.Equals(goods.Yard)) continue;
                (with ??= new List<(long shipment, long kg)>()).Add((c.Shipment, c.MassKg));
                kg += c.MassKg;
                start = math.max(start, off.Tick);
                m_RailOff.RemoveAt(i--);
            }

            return with;
        }

        /// <summary>Puts them on the last lorry <see cref="Drive"/> sent, or where none could go, has them arrive when its goods do.</summary>
        void SendWith(List<(long shipment, long kg)> with)
        {
            if (with == null) return;
            if (m_LastLorry >= 0)
            {
                m_With[m_LastLorry] = with;
                return;
            }

            foreach ((long shipment, long _) in with)
            {
                m_ByEstimate.Add(shipment);
                m_Arrivals.Add((m_LastAt, m_Sequence++, shipment));
            }
        }

        /// <summary>The other shipments of a lorry are unloaded, or lost with it, at <paramref name="tick"/>: a part of each is delivered.</summary>
        void FinishWith(int agent, ulong tick)
        {
            if (!m_With.TryGetValue(agent, out List<(long shipment, long kg)> with)) return;
            m_With.Remove(agent);
            foreach ((long shipment, long _) in with) m_Arrivals.Add((tick, m_Sequence++, shipment));
        }

        /// <summary>Whether a lorry has goods of a shipment: its own, or one that shares it.</summary>
        public bool Carries(int agent, long shipment) =>
            m_InTransit.TryGetValue(agent, out Vehicle v) && (v.Shipment == shipment || m_With.TryGetValue(agent, out List<(long shipment, long kg)> with) && with.Exists(w => w.shipment == shipment));

        /// <summary>The shipments of a lorry with the kilograms of each, together what it carries.</summary>
        void PartsOf(int agent, Vehicle v, List<(long shipment, long kg)> into)
        {
            into.Clear();
            long left = v.Load.MassKg;
            if (m_With.TryGetValue(agent, out List<(long shipment, long kg)> with))
            {
                foreach ((long shipment, long kg) in with)
                {
                    long part = math.min(left, kg);
                    into.Add((shipment, part));
                    left -= part;
                }
            }

            into.Insert(0, (v.Shipment, left));
        }

        readonly List<(long shipment, long kg)> m_Parts = new();

        /// <summary>How many real vans and lorries those on the road and loading stand for (<see cref="TrafficAgent.StandsFor"/>; of a game from before that, by their loads).</summary>
        public long LorriesStoodFor
        {
            get
            {
                long sum = 0;
                foreach (KeyValuePair<int, Vehicle> kv in m_InTransit)
                {
                    int drawnFor = m_Bound != null && (uint)kv.Key < (uint)m_Bound.Agents.Count ? m_Bound.Agents[kv.Key].StandsFor : 1;
                    sum += math.max(drawnFor, kv.Value.Load.StandsFor);
                }

                return sum;
            }
        }

        /// <summary>The version of <see cref="WriteSupply"/>.</summary>
        internal const int SupplyVersion = 2;

        /// <summary>Writes which lorries carry several shipments, and since version 2 the loads that are not drawn (FreightSupplySaveSection).</summary>
        internal void WriteSupply(BinaryWriter w)
        {
            w.Write(m_With.Count);
            foreach (KeyValuePair<int, List<(long shipment, long kg)>> kv in m_With)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Count);
                foreach ((long shipment, long kg) in kv.Value)
                {
                    w.Write(shipment);
                    w.Write(kg);
                }
            }

            WriteReckoned(w);
        }

        /// <summary>Reads what <see cref="WriteSupply"/> wrote, after the lorries themselves; what a lorry the traffic no longer has carried is delivered now.</summary>
        internal void ReadSupply(BinaryReader r, int version = SupplyVersion)
        {
            ForgetSupply();
            ulong now = m_Tick();
            int lorries = Core.Saving.BoundedRead.Count(r, 8, what: "the lorries with several shipments");
            for (int i = 0; i < lorries; i++)
            {
                int agent = r.ReadInt32();
                int count = Core.Saving.BoundedRead.Count(r, 16, what: "a lorry's shipments");
                var with = new List<(long shipment, long kg)>(count);
                for (int k = 0; k < count; k++) with.Add((r.ReadInt64(), r.ReadInt64()));
                m_With[agent] = with;
                if (!m_InTransit.ContainsKey(agent)) FinishWith(agent, now);
            }

            if (version >= 2) ReadReckoned(r);
        }

        /// <summary>A save from before lorries were shared: each has one shipment, and every load was drawn.</summary>
        internal void ForgetSupply()
        {
            m_With.Clear();
            m_Reckoned.Clear();
            Sampling.Clear();
            Stats.Reckoned = 0;
        }
    }
}
