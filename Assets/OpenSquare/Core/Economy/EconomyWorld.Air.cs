namespace OpenSquare.Core.Economy
{
    // Trade by airports with a cargo shed (issue #1421, docs/ECONOMY.md "Air cargo").
    public sealed partial class EconomyWorld
    {
        // The trade being made: whether its shares have gone (or could not go) by air, whether this round is for them alone,
        // the rounds that adds, and what the airport was last asked for, which its booking is made with.
        bool m_AirShared, m_AirSharesOnly;
        int m_AirRounds;
        long m_AirWantedKg;

        /// <summary>Whether an airport's cargo sheds answer for a link.</summary>
        bool ByAirport(ExternalLink l) => l.View.Mode == TransportMode.Air && l.View.Airport != 0 && Services.Air != null;

        /// <summary>Whether a link leads beyond the neighbours: to the country and the world together, so part of its trade crosses a border.</summary>
        bool Abroad(ExternalLink l) => m_Regions[l.View.RegionId].Kind == RegionKind.OutsideWorld;

        void StartAirTrade()
        {
            m_AirShared = m_AirSharesOnly = false;
            m_AirRounds = 0;
            m_AirWantedKg = 0;
        }

        /// <summary>
        /// Kilograms an airport takes of a trade; none once goods of it went by air, or each round would take a share of what
        /// is left, and what an airport has no room for would come back to it in crumbs.
        /// </summary>
        long AirRoomKg(ExternalLink l, GoodDef good, Freight.FreightDirection direction, long wantedMu)
        {
            if (m_AirShared && !m_AirSharesOnly) return 0;
            m_AirWantedKg = EconomyMath.MulDiv(wantedMu, good.MassKgPerUnit, EconomyMath.MilliPerUnit);
            return Services.Air.RoomKg(l.View.Airport, good, Abroad(l), direction == Freight.FreightDirection.Import, m_AirWantedKg, m_AirSharesOnly);
        }

        /// <summary>
        /// Express, mail, fresh and other goods that need care go by air whatever the road costs: when a firm is about to trade
        /// beyond the map another way, the good's shares go first, by the airport that costs least, once for each trade.
        /// Changes the round's link, region and freight when one takes them.
        /// </summary>
        bool SharesByAir(GoodDef good, Firm firm, Freight.FreightDirection direction, long wantedMu, ref ExternalLink link, ref ExternalRegion region, ref long freight)
        {
            if (m_AirShared || Services.Air == null || link == null || good.IsService || ByAirport(link)) return false;
            bool import = direction == Freight.FreightDirection.Import;
            int g = good.Index;
            ExternalLink best = null;
            ExternalRegion there = null;
            long bestGain = long.MinValue, bestFreight = 0;
            m_AirSharesOnly = true;
            foreach (ExternalLink l in m_Links)
            {
                if (!ByAirport(l) || LinkRoomFor(l, good, firm, direction, wantedMu) <= 0) continue;
                long f = LinkFreightPerUnit(l, good, firm, direction);
                for (int k = 0; k < l.RegionCount; k++)
                {
                    ExternalRegion r = m_Regions[l.RegionAt(k)];
                    if (import ? r.SoldToday[g] >= r.SupplyMuPerDay[g] : r.BoughtToday[g] >= r.DemandMuPerDay[g]) continue;
                    long gain = import ? -(r.Price[g] + f) : r.Price[g] - f;
                    if ((!import && gain <= 0) || (best != null && gain <= bestGain)) continue;
                    bestGain = gain;
                    bestFreight = f;
                    best = l;
                    there = r;
                }
            }

            if (best == null)
            {
                m_AirSharesOnly = false;
                return false;
            }

            m_AirShared = true;
            m_AirRounds = 1;
            link = best;
            region = there;
            freight = bestFreight;
            return true;
        }

        /// <summary>Whether to look again without the airport, after a round by it came to nothing (its share of what the firm can pay for is too small to send): once for each trade.</summary>
        bool PassOverAir(ExternalLink link)
        {
            if (link == null || !ByAirport(link) || (m_AirShared && !m_AirSharesOnly)) return false;
            m_AirShared = true;
            m_AirRounds = 1;
            return true;
        }

        /// <summary>The booking of goods that go by an airport.</summary>
        Freight.TerminalBooking BookByAir(ExternalLink l, GoodDef good, Freight.FreightDirection direction, long kg)
        {
            m_AirShared = true;
            return new Freight.TerminalBooking
            {
                Terminal = l.View.Airport, Kg = kg,
                ByAir = Services.Air.Book(l.View.Airport, good, Abroad(l), direction == Freight.FreightDirection.Import, kg, m_AirWantedKg, m_AirSharesOnly),
            };
        }
    }
}
