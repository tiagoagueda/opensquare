namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What an airport earns from its cargo (issue #1421; docs/AVIATION.md "Air
    /// cargo"): the rent of its cargo buildings and its share of the cargo firms'
    /// handling (<see cref="AirCargoRules.RentEur"/>, <see cref="AirCargoRules.FeeEurT"/>).
    /// The firms pay their own staff (decision AC4).
    /// </summary>
    public static class AirCargoCharges
    {
        /// <summary>The budget line of rent and handling fees.</summary>
        public const string CargoLine = "tariff:airport_cargo";

        /// <summary>The handling fee for goods flown in or out, cents.</summary>
        public static long FeeCents(long kg, AerodromeRules rules = null) =>
            kg <= 0 ? 0 : (long)System.Math.Round(kg * (rules ?? AerodromeRules.Current).Cargo.FeeEurT / 10.0);

        /// <summary>
        /// Pays the airport's cargo income, cents, into the city's budget: at a concession the operator keeps it and the
        /// city gets its fee on it (decision AC4), as with the airport's other charges.
        /// </summary>
        public static void Pay(Economy.MunicipalBudget budget, bool concession, long cents)
        {
            if (concession) cents = cents * AerodromeRules.Current.ConcessionFeeBp / 10_000;
            if (cents > 0) budget?.Receive(concession ? AirportCharges.ConcessionLine : CargoLine, cents);
        }

        /// <summary>The yearly rent of an airport's open cargo buildings, cents.</summary>
        public static long RentCentsPerYear(Airport airport, AerodromeRules rules = null)
        {
            if (airport?.Plan == null) return 0;
            double m2 = 0;
            foreach (AirportPart p in airport.Plan.Parts)
            {
                if (AirportCargo.IsBuilding(p.Kind) && AirportCargo.LacksOf(airport.Plan, p, airport.Today) == CargoLack.None) m2 += AirportCargo.AreaM2(p);
            }

            return (long)System.Math.Round(m2 * (rules ?? AerodromeRules.Current).Cargo.RentEur) * 100;
        }
    }
}
