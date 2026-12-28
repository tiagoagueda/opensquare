using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The light aircraft in the budget (issue #1430; docs/AVIATION.md "Light
    /// aircraft"): a landing fee for each landing and touch-and-go, and the
    /// fuel each takes on when it parks, on the lines the airliners' are on
    /// (<see cref="AirportCharges"/>). They pay no air navigation fee (aircraft
    /// under 2 t are exempt in most countries [E]) and no passenger charge.
    /// </summary>
    public static class LightCharges
    {
        static Airport AirportOf(AirportBook book, LightAircraft a) =>
            book == null || a == null || a.AirfieldId <= 0 || a.AirfieldId > int.MaxValue ? null : book.Find((int)a.AirfieldId);

        /// <summary>Books a landing's fee at the city's airport, or the concession's share of it. Returns what the city got, cents, for the <paramref name="standsFor"/> real landings a drawn one is (#1782).</summary>
        public static long BookLanding(AirportBook book, MunicipalBudget budget, LightAircraft a, bool touch, int standsFor = 1)
        {
            Airport airport = AirportOf(book, a);
            if (airport == null) return 0;
            AerodromeRules r = AerodromeRules.Current;
            long fee = touch ? r.LightTouchFeeCents : r.LightLandingFeeCents;
            bool concession = airport.Plan != null && airport.Plan.Ownership == AirportOwnership.Concession;
            if (concession) fee = fee * r.ConcessionFeeBp / 10_000;
            fee = TransitSampling.Real(fee, standsFor);
            if (fee > 0) budget?.Receive(concession ? AirportCharges.ConcessionLine : AirportCharges.LandingLine, fee);
            return fee;
        }

        /// <summary>Whether an airport sells fuel to light aircraft: it has an open bowser bay or fuel farm.</summary>
        public static bool SellsFuel(Airport airport)
        {
            if (airport?.Plan == null) return false;
            foreach (AirportPart p in airport.Plan.Parts)
            {
                if (p.Kind == AirportPartKind.BowserBay && p.IsOpenOn(airport.Today)) return true;
            }

            return AirportFuel.HasFarm(airport.Plan, airport.Today);
        }

        /// <summary>
        /// Books the fuel one takes on: the city buys it at the region's price and
        /// sells it for that and the into-plane fee, where it runs the airport and
        /// fuel is sold there. Avgas is kept apart from the jet fuel, so a fuel
        /// farm's stock is not drawn on for it. The money is for the <paramref name="standsFor"/> aircraft the drawn one is, as an
        /// airliner's (<see cref="AirportCharges.BookFuel"/>).
        /// </summary>
        public static (long bought, long sold) BookFuel(AirportBook book, MunicipalBudget budget, LightAircraft a, double litres, int standsFor = 1)
        {
            Airport airport = AirportOf(book, a);
            if (a?.Type == null || !(litres > 0) || !SellsFuel(airport)) return (0, 0);
            AerodromeRules r = AerodromeRules.Current;
            if (!a.Type.Avgas && AirportFuel.HasFarm(airport.Plan, airport.Today))
            {
                litres = AirportFuel.Draw(airport.Plan, airport.Today, (long)Math.Round(litres), r);
            }

            if (airport.Plan.Ownership != AirportOwnership.City) return (0, 0);
            long price = a.Type.Avgas ? r.AvgasCentsPerLitre : r.JetFuelCentsPerLitre;
            long bought = TransitSampling.Real((long)Math.Round(litres * price), standsFor);
            long sold = TransitSampling.Real((long)Math.Round(litres * (price + r.IntoPlaneFeeCentsPerLitre)), standsFor);
            budget?.Pay(AirportCharges.FuelPurchaseLine, bought);
            budget?.Receive(AirportCharges.FuelSaleLine, sold);
            return (bought, sold);
        }
    }
}
