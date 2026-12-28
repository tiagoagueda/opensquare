using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// What private companies build of the utilities, whichever kind they are: a telecom operator's masts and fibre
    /// (issue #1412, <see cref="TelecomCompanies"/>) and direct-current links (issue #1756, <see cref="PowerLinkCompanies"/>).
    /// </summary>
    public static class CompanyUtilities
    {
        /// <summary>The owner key (<see cref="Owners"/>) of the company a facility or line belongs to, or null for whoever the ruleset gives its layer.</summary>
        public static string OwnerKeyOf(EntityManager em, Entity thing) =>
            TelecomCompanies.OwnerOf(em, thing) is string telecom ? Owners.TelecomOperator(telecom)
            : PowerLinkCompanies.OwnerOf(em, thing) is string link ? Owners.PowerLink(link) : null;

        /// <summary>
        /// Whether a removal asks nothing of the state although the layer is the state's: a telecom operator's mast or
        /// cable, and a link of a company someone plays, whose offices alone may order it (<c>CommandOwners.UtilityAt</c>).
        /// A link nobody plays stays as safe from the town as the state's own.
        /// </summary>
        public static bool NotTheStates(EntityManager em, Entity thing) =>
            TelecomCompanies.OwnerOf(em, thing) != null ||
            (PowerLinkCompanies.OwnerOf(em, thing) is string link && CompanyBooks.IsPlayed(PowerLinkCompanies.CompanyOf(link)));

        /// <summary>Why a company may not build this anywhere now, or null.</summary>
        public static string TypeRefusal(EntityManager em, FacilityType type) =>
            PowerLinkCompanies.Builds(type) ? PowerLinkCompanies.TypeRefusal(em, type) : TelecomCompanies.TypeRefusal(em, type);

        /// <inheritdoc cref="TypeRefusal(EntityManager, FacilityType)"/>
        public static string TypeRefusal(EntityManager em, LineType type) =>
            PowerLinkCompanies.Builds(type) ? PowerLinkCompanies.TypeRefusal(em, type) : TelecomCompanies.TypeRefusal(em, type);

        /// <summary>Why a company may not place this here, or null.</summary>
        public static string CheckFacility(EntityManager em, FacilityType type, float3 position) =>
            PowerLinkCompanies.Builds(type) ? PowerLinkCompanies.CheckFacility(em, type, position) : TelecomCompanies.CheckFacility(em, type, position);

        /// <summary>Why a company may not lay this here, or null.</summary>
        public static string CheckLine(EntityManager em, LineType type, float3 from, float3 to) =>
            PowerLinkCompanies.Builds(type) ? PowerLinkCompanies.CheckLine(em, type, from, to) : TelecomCompanies.CheckLine(em, type, from, to);
    }
}
