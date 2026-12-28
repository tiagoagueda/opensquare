using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.UI
{
    // A converter station's card, and that of a direct-current cable's way out of the map (issue #1756): what its link
    // carries and loses, the price of electricity at either end, what that earns, and whose it is.
    public sealed partial class UtilityFacilityInspector
    {
        static string Megawatts(long watts) => DisplayUnits.Number(Math.Abs(watts) / 1_000_000.0, "#,0.#") + " MW";

        static string PerMwh(long cents) => DisplayUnits.Money(cents / 100.0, "#,0.00");

        static void DirectCurrentRows(EntityManager em, Entity station, FacilityType type, InspectView view)
        {
            UtilityStatus.Converters.TryGetValue(station, out (ConverterState state, int link) at);
            if (at.state == ConverterState.CableTaken)
            {
                // TRANSLATORS: A warning on a converter station's card: the direct-current cable that reaches it serves another pair of stations already
                view.Row(IconKind.Warning, Translations.T("Its cable carries another link already: it needs one of its own."), null, FactTone.Warning);
            }

            if (at.state == ConverterState.Linked && at.link >= 0 && at.link < UtilityStatus.DirectLinks.Count)
            {
                LinkRows(station, UtilityStatus.DirectLinks[at.link], view);
            }

            if (PowerLinkCompanies.IsLanding(type)) return;
            if (!LinkCompanyRow(em, station, view))
            {
                NetworkPieceCard.OwnerRow(view, Transmission.StateOwns(UtilityRules.Current, type),
                    Translations.T("Part of the state's network: the state builds and runs it."));
            }
        }

        static void LinkRows(Entity station, in DirectLinkStatus link, InspectView view)
        {
            DirectCurrentFlow flow = link.Flow;
            string most = Megawatts(link.Capacity);
            // TRANSLATORS: A tooltip on a converter station's card. {0} is the length of the direct-current cable to the station at its other end
            string length = Translations.T("Its cable is {0} long.", DisplayUnits.Length(link.CableM));
            if (flow.Delivered == 0)
            {
                // TRANSLATORS: A row on a converter station's card: its direct-current cable carries no power now. {0} is the most it can carry, as 1,000 MW
                view.Row(IconKind.PowerLine, Translations.T("Carries nothing now, at most {0}", most),
                    // TRANSLATORS: A tooltip on a converter station's card: when its direct-current cable carries power
                    Translations.T("It carries power to where electricity costs more, once that pays for what is lost on the way, or to where there is none.") + "\n" + length);
                return;
            }

            view.Row(IconKind.PowerLine, link.ArrivesAt(station)
                // TRANSLATORS: A row on a converter station's card: power comes in over its direct-current cable. {0} is what arrives, {1} the most it can carry, both as 1,000 MW
                ? Translations.T("{0} comes in, of at most {1}", Megawatts(flow.Delivered), most)
                // TRANSLATORS: A row on a converter station's card: power goes out over its direct-current cable. {0} is what is sent, {1} the most it can carry, both as 1,000 MW
                : Translations.T("{0} goes out, of at most {1}", Megawatts(flow.Sent), most), length);
            // TRANSLATORS: A row on a converter station's card. {0} is an amount of power, as 12 MW; {1} is a percentage
            view.Row(IconKind.Statistics, Translations.T("{0} is lost on the way ({1})", Megawatts(flow.Loss), DisplayUnits.Permille((int)(flow.Loss * 1000 / Math.Max(1, flow.Sent)))),
                // TRANSLATORS: A tooltip on a converter station's card
                Translations.T("Lost in the two stations and in the cable: the fuller the cable, the bigger its share."));
            if (flow.PriceA >= 0 && flow.PriceB >= 0)
            {
                bool a = station == link.StationA;
                // TRANSLATORS: A row on a converter station's card. {0} and {1} are amounts of money: the price of a megawatt-hour of electricity
                view.Row(IconKind.Money, Translations.T("Electricity costs {0} a MWh here, {1} at the other end", PerMwh(a ? flow.PriceA : flow.PriceB), PerMwh(a ? flow.PriceB : flow.PriceA)));
            }

            // TRANSLATORS: A row on a converter station's card. {0} is an amount of money
            view.Row(IconKind.Income, Translations.T("The link earns {0} an hour", DisplayUnits.Money(link.RentCentsPerHour / 100.0)),
                // TRANSLATORS: A tooltip on a converter station's card: what a direct-current link between two electricity grids earns
                Translations.T("The difference in price between its two ends, less what is lost on the way. Half goes to the owner of each station."));
        }

        /// <summary>Names the private company that owns a station or cable; false when none does.</summary>
        internal static bool LinkCompanyRow(EntityManager em, Entity thing, InspectView view)
        {
            string id = PowerLinkCompanies.OwnerOf(em, thing);
            if (id == null) return false;
            OrganisationDefinition org = PowerLinkCompanies.CompanyOf(id);
            // TRANSLATORS: A row on the card of a power cable or converter station. {0} is a company's name (a proper name)
            view.Row(IconKind.Briefcase, Translations.T("Owned by {0}", org?.Name ?? id),
                // TRANSLATORS: A tooltip on the card of a power cable or converter station that a private company owns
                Translations.T("The company built it, pays for its upkeep and keeps what it earns."));
            return true;
        }
    }
}
