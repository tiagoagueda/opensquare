using System;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// Which company's books money goes to (issue #1411): the organisation
    /// that owns the transit operator or the conceded utility layer it was
    /// earned or spent on (<see cref="Owners"/>), and who covers each company
    /// (<see cref="CompanyCover"/>). The simulation books through these, so the
    /// rules are tested without it. The national operator is the state's
    /// (<see cref="StateLedger"/>), never a company's.
    /// </summary>
    public static class CompanyRoutes
    {
        /// <summary>The organisation that owns transit operator <paramref name="operatorId"/> (null: none does, or no governance).</summary>
        public static OrganisationDefinition OfOperator(GovernanceDefinition d, string operatorId)
        {
            if (d == null || d.Organisations.Count == 0 || string.IsNullOrEmpty(operatorId) || operatorId == TransitOperator.NationalId) return null;
            return d.OwnerOf(Owners.TransitOperator(operatorId));
        }

        /// <summary>The organisation that holds the concession of utility layer <paramref name="layerKey"/> (snake_case: <c>water_distribution</c>), when one does.</summary>
        public static OrganisationDefinition OfUtilityLayer(GovernanceDefinition d, string layerKey)
        {
            if (d == null || d.Organisations.Count == 0 || string.IsNullOrEmpty(layerKey)) return null;
            return d.OwnerOf(Owners.UtilityConcession(layerKey));
        }

        /// <summary>
        /// Who covers <paramref name="org"/>'s loss now: the town for a company
        /// it owns (<see cref="OrganisationKind.PublicCompany"/>); nobody for a
        /// private company, whether a person plays it or not, so any private
        /// company can go insolvent. <paramref name="state"/> is not needed for
        /// that, and kept for the callers.
        /// </summary>
        public static CompanyCover CoverOf(GovernanceState state, OrganisationDefinition org)
        {
            if (org == null) return CompanyCover.Owners;
            return org.Kind == OrganisationKind.PublicCompany ? CompanyCover.Town : CompanyCover.None;
        }

        /// <summary>
        /// Whether the money of operator <paramref name="op"/> is the town's
        /// own: its company's lines are paid for on the municipal budget, and
        /// the company's books only mirror them.
        /// </summary>
        public static bool TownPays(TransitOperator op) => op != null && op.Kind == OperatorKind.Municipal;

        /// <summary>
        /// Books a leg a company's vehicle ran: <paramref name="km"/> vehicle-km
        /// and <paramref name="hours"/> vehicle-hours of type
        /// <paramref name="type"/>. Crews to <see cref="CompanyMoney.Staff"/>,
        /// energy and wear to <see cref="CompanyMoney.Energy"/>; on a
        /// concession the town's price per km to <see cref="CompanyMoney.Contract"/>,
        /// and on the main lines the track access charge
        /// (<paramref name="trackAccessPerKmCents"/>) to <see cref="CompanyMoney.TrackAccess"/>,
        /// for every operator, the town's own company's included: its charge
        /// is paid on the town's budget with its other running costs
        /// (BusService), and its books show it, so the town's compensation covers it.
        /// <paramref name="access"/> splits the leg where it runs through companies' tunnels
        /// (issue #1414); null charges all of it as on any main line.
        /// </summary>
        public static void BookLeg(CompanyAccounts accounts, OrganisationDefinition org, int month, TransitOperator op, TransitVehicleType type,
            double km, double hours, long trackAccessPerKmCents, TrackAccess access = null)
        {
            if (accounts == null || org == null || op == null || type == null || (km <= 0 && hours <= 0)) return;
            long capital = org.CapitalCents;
            accounts.Book(org.Id, capital, month, CompanyMoney.Staff, (long)Math.Round(type.HourCostCents * Math.Max(0, hours)));
            accounts.Book(org.Id, capital, month, CompanyMoney.Energy, (long)Math.Round(type.CostPerKmCents * Math.Max(0, km)));
            if (op.Kind == OperatorKind.Concession)
            {
                accounts.Book(org.Id, capital, month, CompanyMoney.Contract, (long)Math.Round(op.PricePerKmCents * Math.Max(0, km) * accounts.PriceBp(org.Id) / 10_000.0));
            }

            if (TransitRules.PaysTrackAccess(type.Mode))
            {
                accounts.Book(org.Id, capital, month, CompanyMoney.TrackAccess,
                    (long)Math.Round(trackAccessPerKmCents * Math.Max(0, access?.OpenKm ?? km)) + (access?.DueCents ?? 0));
            }
        }

        /// <summary>
        /// Books a fare paid on a company's line: the company keeps it on a
        /// net-cost concession and on its own account (<see cref="OperatorKind.Commercial"/>); on a gross-cost one the town does. The town's
        /// own company's fares are the town's, but its books show them, so its
        /// month's result is what the town makes or loses on it.
        /// </summary>
        public static void BookFare(CompanyAccounts accounts, OrganisationDefinition org, int month, TransitOperator op, long cents)
        {
            if (accounts == null || org == null || op == null || cents <= 0) return;
            bool keeps = TownPays(op) || op.Kind == OperatorKind.Commercial || (op.Kind == OperatorKind.Concession && op.Contract == ConcessionContract.NetCost);
            if (keeps) accounts.Book(org.Id, org.CapitalCents, month, CompanyMoney.Fares, cents);
        }
    }
}
