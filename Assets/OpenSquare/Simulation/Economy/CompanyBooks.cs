using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Economy
{
    /// <summary>
    /// The simulation's way into companies' books (issue #1411,
    /// <see cref="CompanyAccounts"/>): the company that owns a transit
    /// operator or holds a utility layer's concession, the month to book to,
    /// and whether a private company can pay for something. Nothing is
    /// booked without a governance file with organisations, nor in the
    /// scenario editor.
    /// </summary>
    public static class CompanyBooks
    {
        /// <summary>The running game's governance, when it has organisations and money is real.</summary>
        public static GovernanceDefinition Definition
        {
            get
            {
                if (GameSession.IsScenarioEditor) return null;
                GovernanceDefinition d = GovernanceSession.Current?.Definition;
                return d != null && d.Organisations.Count > 0 ? d : null;
            }
        }

        /// <summary>The calendar month of <paramref name="calendarMs"/> as books count it.</summary>
        public static int MonthOf(long calendarMs) => (int)GameCalendar.MonthNumber(calendarMs);

        /// <summary>The calendar month now, from the clock.</summary>
        public static int Month(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(SimClock));
            return q.TryGetSingleton(out SimClock clock) ? MonthOf(clock.CalendarMs) : 0;
        }

        /// <summary>The company that owns transit operator <paramref name="operatorId"/>, or null.</summary>
        public static OrganisationDefinition OfOperator(string operatorId) => CompanyRoutes.OfOperator(Definition, operatorId);

        /// <summary>The company that holds utility layer <paramref name="layer"/>'s concession, or null.</summary>
        public static OrganisationDefinition OfLayer(UtilityLayer layer) => CompanyRoutes.OfUtilityLayer(Definition, DataTable.SnakeCase(layer.ToString()));

        /// <summary>Whether a person plays <paramref name="org"/> now (issue #1412): false for none.</summary>
        public static bool IsPlayed(OrganisationDefinition org) => org != null && GovernanceSession.Current?.IsPlayed(org.Id) == true;

        /// <summary>Who covers <paramref name="org"/> now.</summary>
        public static CompanyCover CoverOf(OrganisationDefinition org) => CompanyRoutes.CoverOf(GovernanceSession.Current, org);

        /// <summary>Books money to <paramref name="org"/>'s books (nothing for none).</summary>
        public static void Book(OrganisationDefinition org, int month, CompanyMoney money, long cents)
        {
            if (org != null) CompanyAccounts.Current.Book(org.Id, org.CapitalCents, month, money, cents);
        }

        /// <summary>
        /// Whether <paramref name="org"/> may spend <paramref name="cents"/>
        /// now: true when it is nobody's, or the town covers it; a private
        /// company, played or not, only out of its cash.
        /// </summary>
        public static bool CanAfford(OrganisationDefinition org, long cents) =>
            org == null || CompanyAccounts.Current.CanAfford(org.Id, org.CapitalCents, CoverOf(org), cents);

        /// <summary>What the company of transit operator <paramref name="operatorId"/> asks against the rules' price, basis points: more after an insolvency (issue #1786).</summary>
        public static int PriceBp(string operatorId) => CompanyAccounts.Current.IsEmpty ? 10_000 : CompanyAccounts.Current.PriceBp(OfOperator(operatorId)?.Id);

        /// <summary>Whether <paramref name="org"/> is out of business after an insolvency (issue #1786): false for none.</summary>
        public static bool IsOut(OrganisationDefinition org) => org != null && CompanyAccounts.Current.Of(org.Id)?.IsOut == true;

        /// <summary>Why <paramref name="org"/> can take nothing on now (English, marked), or null.</summary>
        public static string OutRefusal(OrganisationDefinition org) =>
            IsOut(org) ? Core.Localization.Translations.Mark("The company went insolvent and is out of business for some years.") : null;

        /// <summary>The operator a new line of <paramref name="mode"/> gets: the rules' own, or the town's company while that one's is out of business.</summary>
        public static TransitOperator NewLineOperator(TransitMode mode)
        {
            TransitOperator op = TransitRules.Current.DefaultOperatorFor(mode);
            return IsOut(OfOperator(op.Id)) ? TransitRules.Current.Operator(TransitOperator.MunicipalId) ?? op : op;
        }

        /// <summary>The companies that own one of the rules' transit operators (the state's aside), in script order.</summary>
        public static List<OrganisationDefinition> TransitCompanies(GovernanceDefinition d)
        {
            var list = new List<OrganisationDefinition>();
            if (d == null) return list;
            foreach (OrganisationDefinition org in d.Organisations)
            {
                foreach (TransitOperator op in TransitRules.Current.Operators)
                {
                    if (op.Id != TransitOperator.NationalId && org.OwnsKey(Owners.TransitOperator(op.Id)))
                    {
                        list.Add(org);
                        break;
                    }
                }
            }

            return list;
        }

        /// <summary>Why a private company cannot pay this now, or null.</summary>
        public static string CannotAfford(OrganisationDefinition org, long cents) =>
            CanAfford(org, cents) ? null : Core.Localization.Translations.Mark("The company cannot afford it.");
    }
}
