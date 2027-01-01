using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // Air cargo by the airports' sheds (issue #1421, docs/ECONOMY.md "Air cargo"). An airport without one keeps the estimate it always had.
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>The goods waiting for planes and aboard them, and what the airports' sheds take: the economy's air trade and the planes' freight in one.</summary>
        public AirFreightBook Air { get; } = new AirFreightBook();

        /// <summary>The city's airports; null: none known, and what their sheds do stands still.</summary>
        public Func<AirportBook> Airports { get; set; }

        /// <summary>Whether a plane (its id) is in the air traffic; null: not asked, and goods stay aboard until the flights say otherwise.</summary>
        public Func<long, bool> FlyingPlane { get; set; }

        readonly List<AirGoodsOff> m_AirOff = new();
        readonly List<long> m_AirSplits = new();
        EconomyWorld m_AirEconomy;

        /// <summary>Forgets the goods of another game when a new economy starts.</summary>
        internal void FollowEconomy()
        {
            EconomyWorld economy = EconomySession.Current;
            if (ReferenceEquals(economy, m_AirEconomy)) return;
            if (m_AirEconomy != null) Air.Clear();
            m_AirEconomy = economy;
        }

        void UpdateAir()
        {
            FollowEconomy();
            AirportBook airports = Airports?.Invoke();
            EconomyWorld economy = EconomySession.Current;
            if (airports == null || economy == null) return;
            Air.KeepPlanes(FlyingPlane);
            if (Calendar != null) Air.StandsFor = TransitSampling.Factor(Calendar().msPerTick, 1);   // as the flights' (AirTrafficSystem)
            Air.Refresh(airports, economy.Budget, Core.Calendar.GameCalendar.DayNumber(economy.NowMs));
        }

        /// <summary>
        /// A shipment by an airport with a cargo shed: an import waits beyond the map for a plane in; an export goes by lorry
        /// from the seller to the airport's truck docks and waits there for one out. False: the airport has gone meanwhile.
        /// </summary>
        bool DispatchByAir(in Shipment shipment, ulong now)
        {
            GoodDef good = GoodOf(shipment.Good);
            if (shipment.FromFirm < 0)
            {
                m_Remaining[shipment.Id] = Air.ConsignImport(shipment, good);
                return true;
            }

            if (!Air.TryExport(shipment, good, out Consignment goods)) return false;
            m_Remaining[shipment.Id] = Drive(shipment.Id, shipment.From, shipment.FromFirm, shipment.LinkId, goods.Yard, -1, shipment.LinkId, goods.Cargo, goods.MassKg, now, goods,
                good?.Adr ?? Core.Underground.AdrTunnelCode.None, good, Core.Freight.StockClass.None, packed: true);
            return true;
        }

        /// <summary>
        /// What came off planes: exports have left the map and are delivered, imports go on by lorry from the truck docks to the
        /// buyer, the parts of one shipment off together in the same lorries. Goods whose airport went are delivered now.
        /// </summary>
        void TakeOffPlanes(ulong now)
        {
            m_AirOff.Clear();
            m_AirSplits.Clear();
            Air.TakeOff(m_AirOff, m_AirSplits);
            foreach (long id in m_AirSplits)
            {
                m_Remaining[id] = (m_Remaining.TryGetValue(id, out int left) ? left : 1) + 1;
            }

            for (int i = 0; i < m_AirOff.Count; i++)
            {
                AirGoodsOff off = m_AirOff[i];
                AirGoods goods = off.Goods;
                if (off.Released || !goods.IsImport)
                {
                    m_Arrivals.Add((off.Released ? now : off.Tick, m_Sequence++, goods.Shipment));
                    continue;
                }

                int parts = 1;
                long kg = goods.MassKg;
                ulong start = math.max(now, off.Tick);
                for (int k = i + 1; k < m_AirOff.Count; k++)
                {
                    AirGoodsOff other = m_AirOff[k];
                    if (other.Released || other.Goods.Shipment != goods.Shipment || !other.Docks.Equals(off.Docks)) continue;
                    parts++;
                    kg += other.Goods.MassKg;
                    start = math.max(start, other.Tick);
                    m_AirOff.RemoveAt(k--);
                }

                int before = m_Remaining.TryGetValue(goods.Shipment, out int l) ? l : parts;
                GoodDef good = GoodOf(goods.Good);
                int vehicles = Drive(goods.Shipment, off.Docks, -1, goods.LinkId, goods.To, goods.ToFirm, goods.LinkId, goods.Cargo, kg, start, null,
                    good?.Adr ?? Core.Underground.AdrTunnelCode.None, good, Core.Freight.StockClass.None, packed: true);
                m_Remaining[goods.Shipment] = before + vehicles - parts;
            }
        }

        /// <summary>Writes the air cargo (AirFreightSaveSection).</summary>
        internal void WriteAir(System.IO.BinaryWriter w) => Air.Write(w);

        /// <summary>Reads what <see cref="WriteAir"/> wrote; lorries to the docks the traffic no longer has already delivered their goods.</summary>
        internal void ReadAir(System.IO.BinaryReader r)
        {
            Air.Read(r);
            Air.Landside.KeepLorries(agent => m_InTransit.ContainsKey(agent));
            m_AirEconomy = EconomySession.Current;
        }
    }
}
