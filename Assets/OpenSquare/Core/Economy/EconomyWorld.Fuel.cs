using System;

namespace OpenSquare.Core.Economy
{
    // Fuel the town's power plants buy (issue #1812, docs/ECONOMY.md "Coal and salt").
    public sealed partial class EconomyWorld
    {
        /// <summary>
        /// A power plant buys a day's fuel: from the town's own mines first, the
        /// cheapest that asks no more than <paramref name="mostCents"/> a unit,
        /// the rest from outside. The plant's own bill (<c>UtilityCosts</c>)
        /// already pays for all of it at that price, haul included; this pays
        /// the mines their share. Returns the milli-units they sold.
        /// </summary>
        public long BuyPlantFuel(string goodId, long wantedMu, long mostCents)
        {
            GoodDef good = Catalog.Good(goodId);
            if (good == null || wantedMu <= 0) return 0;
            int g = good.Index;
            long left = wantedMu;
            while (left > 0)
            {
                Firm best = null;
                foreach (Firm f in m_Firms)
                {
                    if (f.State != FirmState.Active || f.Industry.Kind != IndustryKind.Producer || f.Stock[g] <= 0 || f.Price[g] > mostCents) continue;
                    if (!f.Industry.Outputs.Exists(r => r.Good == g)) continue;
                    if (best == null || f.Price[g] < best.Price[g]) best = f;
                }

                if (best == null) break;
                long qty = Math.Min(left, best.Stock[g]);
                long value = EconomyMath.Value(qty, best.Price[g]);
                best.Stock[g] -= qty;
                best.SoldToday[g] += qty;
                best.Cash += value;
                best.ThisMonth.Sales += value;
                m_ThisMonth[g].PriceSumCents += best.Price[g];
                m_ThisMonth[g].PriceCount++;
                left -= qty;
            }

            m_ThisMonth[g].ConsumedMu += wantedMu;
            if (left > 0)
            {
                // Bought in: room for a mine of the town's own.
                long outside = EconomyMath.Value(left, mostCents);
                m_ThisMonth[g].ImportedMu += left;
                m_ThisMonth[g].ImportValueCents += outside;
                m_ThisMonth[g].ImportCents += outside;
            }

            return wantedMu - left;
        }
    }
}
